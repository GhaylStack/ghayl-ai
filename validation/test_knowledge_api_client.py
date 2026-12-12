"""Acceptance-client credential renewal tests; no server, network or real credentials."""
import base64
import io
import json
import unittest
from unittest.mock import patch
from urllib.error import HTTPError, URLError

from knowledge_api_acceptance import ApiError, Client, IDENTITY, KNOWLEDGE, RejectRedirects


ORIGIN = 'http://127.0.0.1:5080'
NOW = 1_800_000_000


def jwt(expiry, subject='test-user', tenant='acme'):
    payload = json.dumps({'exp': expiry, 'sub': subject, 'tenant': tenant}).encode()
    encoded = base64.urlsafe_b64encode(payload).decode().rstrip('=')
    return 'eyJhbGciOiJIUzI1NiJ9.' + encoded + '.synthetic-signature'


class Response:
    def __init__(self, status, payload):
        self.status, self.payload = status, payload

    def __enter__(self):
        return self

    def __exit__(self, *args):
        return False

    def read(self):
        return self.payload


class FakeHTTP:
    def __init__(self, *replies):
        self.replies, self.requests = list(replies), []

    def open(self, request, timeout):
        self.requests.append(request)
        if not self.replies:
            raise AssertionError('Unexpected extra HTTP request')
        reply = self.replies.pop(0)
        if isinstance(reply, Exception):
            raise reply
        status, value = reply
        payload = json.dumps(value).encode()
        if status >= 300:
            raise HTTPError(request.full_url, status, 'Synthetic failure',
                            {'Location': 'https://outside.example.invalid/'}, io.BytesIO(payload))
        return Response(status, payload)


class ClientRenewalTests(unittest.TestCase):
    def setUp(self):
        self.clock = patch('knowledge_api_acceptance.time.time', return_value=NOW)
        self.time = self.clock.start()
        self.addCleanup(self.clock.stop)

    def login(self, expiry=NOW + 3600):
        token = jwt(expiry)
        http = FakeHTTP((200, {'accessToken': token, 'refreshToken': 'synthetic-refresh-1'}))
        client = Client(ORIGIN, 'acme')
        client.opener = http
        client.login('test@example.invalid', 'synthetic-password')
        return client, http, token

    def test_valid_session_does_not_refresh_early_or_retain_password(self):
        client, http, token = self.login()
        http.replies.append((200, {'ready': True}))
        self.assertEqual(client.request('GET', KNOWLEDGE+'/status'), (200, {'ready': True}))
        self.assertEqual(len(http.requests), 2)
        self.assertIsNone(http.requests[0].get_header('Authorization'))
        self.assertEqual(http.requests[1].get_header('Authorization'), 'Bearer '+token)
        self.assertNotIn('synthetic-password', str(vars(client)))

    def test_near_expiry_renews_once_before_original_request_and_rotates_both_tokens(self):
        client, http, original = self.login()
        self.time.return_value = NOW + 3540  # Exactly the one-minute boundary.
        renewed = jwt(NOW + 7200)
        http.replies.extend([(200, {'token': renewed, 'refreshToken': 'synthetic-refresh-2'}),
                             (200, []), (200, [])])
        client.request('GET', KNOWLEDGE+'/collections')
        client.request('GET', KNOWLEDGE+'/collections')
        renewal = http.requests[1]
        self.assertEqual(renewal.full_url, ORIGIN+IDENTITY+'/token/refresh')
        self.assertEqual(json.loads(renewal.data), {'token': original, 'refreshToken': 'synthetic-refresh-1'})
        self.assertIsNone(renewal.get_header('Authorization'))
        self.assertEqual(renewal.get_header('Tenant'), 'acme')
        self.assertEqual(http.requests[2].get_header('Authorization'), 'Bearer '+renewed)
        self.assertEqual(http.requests[3].get_header('Authorization'), 'Bearer '+renewed)
        self.assertEqual(len(http.requests), 4)

        self.time.return_value = NOW + 7145
        latest = jwt(NOW + 10800)
        http.replies.extend([(200, {'token': latest, 'refreshToken': 'synthetic-refresh-3'}), (200, [])])
        client.request('GET', KNOWLEDGE+'/collections')
        self.assertEqual(json.loads(http.requests[4].data),
                         {'token': renewed, 'refreshToken': 'synthetic-refresh-2'})
        self.assertEqual(http.requests[5].get_header('Authorization'), 'Bearer '+latest)

    def test_expired_owned_session_can_renew_after_a_long_request(self):
        client, http, _ = self.login()
        self.time.return_value = NOW + 4000
        fresh = jwt(NOW + 7600)
        http.replies.extend([(200, {'token': fresh, 'refreshToken': 'synthetic-refresh-2'}), (200, [])])
        client.request('GET', KNOWLEDGE+'/collections')
        self.assertEqual(http.requests[-1].get_header('Authorization'), 'Bearer '+fresh)

    def test_anonymous_and_token_only_foreign_clones_never_refresh(self):
        for token, tenant in [(None, 'acme'), (jwt(NOW-1), 'globex'), (jwt(NOW-1), 'acme')]:
            with self.subTest(tenant=tenant, anonymous=token is None):
                client, http = Client(ORIGIN, tenant, token), FakeHTTP((401, {'status': 401}))
                client.opener = http
                self.assertEqual(client.request('GET', KNOWLEDGE+'/status', expected=(401,))[0], 401)
                self.assertEqual(len(http.requests), 1)
                self.assertEqual(http.requests[0].get_method(), 'GET')

    def test_explicit_tenant_or_authorization_overrides_do_not_refresh(self):
        for headers in [{'tenant': 'globex'}, {'TENANT': 'globex'}, {'Authorization': 'Bearer synthetic-other'}]:
            with self.subTest(header=next(iter(headers))):
                client, http, _ = self.login()
                self.time.return_value = NOW + 3545
                http.replies.append((403, {'status': 403}))
                self.assertEqual(client.request('GET', KNOWLEDGE+'/status', headers=headers, expected=(403,))[0], 403)
                self.assertEqual(len(http.requests), 2)
                self.assertEqual(http.requests[-1].get_method(), 'GET')

    def test_manually_changed_token_or_tenant_cannot_use_login_refresh_credentials(self):
        for attribute, value in [('tenant', 'globex'), ('token', jwt(NOW+3600, subject='other'))]:
            with self.subTest(attribute=attribute):
                self.time.return_value = NOW
                client, http, _ = self.login()
                self.time.return_value = NOW + 3545
                setattr(client, attribute, value)
                http.replies.append((401, {'status': 401}))
                client.request('GET', KNOWLEDGE+'/status', expected=(401,))
                self.assertEqual(len(http.requests), 2)
                self.assertEqual(http.requests[-1].get_method(), 'GET')

    def test_changing_base_cannot_send_either_credential_to_a_new_origin(self):
        client, http, _ = self.login()
        self.time.return_value = NOW + 3545
        client.base = 'http://127.0.0.1:5081'
        with self.assertRaisesRegex(ValueError, 'outside the configured API origin'):
            client.request('GET', KNOWLEDGE+'/status')
        self.assertEqual(len(http.requests), 1)  # Only the earlier login.

    def test_origin_guard_runs_before_refresh_and_redirect_handler_remains_installed(self):
        self.assertTrue(any(isinstance(handler, RejectRedirects) for handler in Client(ORIGIN, 'acme').opener.handlers))
        self.assertIsNone(RejectRedirects().redirect_request(None, None, 307, '', {}, 'https://outside.example.invalid'))
        client, http, _ = self.login()
        self.time.return_value = NOW + 3545
        with self.assertRaisesRegex(ValueError, 'outside the configured API origin'):
            client.request('GET', 'https://outside.example.invalid/source')
        self.assertEqual(len(http.requests), 1)

    def test_unexpected_401_or_403_is_never_retried(self):
        for status in [401, 403]:
            with self.subTest(status=status):
                client, http, _ = self.login()
                http.replies.append((status, {'status': status}))
                with self.assertRaises(ApiError) as failure:
                    client.request('GET', KNOWLEDGE+'/status')
                self.assertEqual(failure.exception.status, status)
                self.assertEqual(failure.exception.path, KNOWLEDGE+'/status')
                self.assertEqual(len(http.requests), 2)

    def test_failed_or_redirected_refresh_stops_original_request_and_redacts_error_body(self):
        for status in [401, 403, 307]:
            with self.subTest(status=status):
                self.time.return_value = NOW
                client, http, original = self.login()
                self.time.return_value = NOW + 3545
                http.replies.append((status, {'token': original, 'refreshToken': 'synthetic-refresh-1'}))
                with self.assertRaises(ApiError) as failure:
                    client.request('GET', KNOWLEDGE+'/status')
                self.assertEqual(failure.exception.path, IDENTITY+'/token/refresh')
                self.assertEqual(failure.exception.status, status)
                self.assertIsNone(failure.exception.body)
                self.assertNotIn(original, str(failure.exception))
                self.assertNotIn('synthetic-refresh-1', str(failure.exception))
                self.assertEqual(client.token, original)
                self.assertEqual(len(http.requests), 2)

    def test_refresh_network_failure_propagates_without_original_request(self):
        client, http, original = self.login()
        self.time.return_value = NOW + 3545
        http.replies.append(URLError('Synthetic offline failure'))
        with self.assertRaises(URLError):
            client.request('GET', KNOWLEDGE+'/status')
        self.assertEqual(client.token, original)
        self.assertEqual(len(http.requests), 2)

    def test_malformed_or_changed_identity_refresh_cannot_install_partial_credentials(self):
        invalid = [None, {}, {'accessToken': jwt(NOW+7200), 'refreshToken': 'new'},
                   {'token': jwt(NOW+7200)}, {'token': jwt(NOW+7200), 'refreshToken': ''},
                   {'token': 'invalid-jwt', 'refreshToken': 'new'}]
        invalid.extend({'token': jwt(expiry, subject, tenant), 'refreshToken': 'new'}
                       for expiry, subject, tenant in [(None, 'test-user', 'acme'),
                           (True, 'test-user', 'acme'), ('later', 'test-user', 'acme'),
                           (NOW+10, 'test-user', 'acme'), (NOW+7200, 'other', 'acme'),
                           (NOW+7200, 'test-user', 'globex')])
        for index, response in enumerate(invalid):
            with self.subTest(case=index):
                self.time.return_value = NOW
                client, http, original = self.login()
                self.time.return_value = NOW + 3545
                http.replies.append((200, response))
                with self.assertRaises(ValueError) as failure:
                    client.request('GET', KNOWLEDGE+'/status')
                self.assertEqual(client.token, original)
                self.assertEqual(client._refresh_token, 'synthetic-refresh-1')
                self.assertNotIn(original, str(failure.exception))
                self.assertEqual(len(http.requests), 2)

    def test_new_login_never_refreshes_or_reuses_the_previous_session(self):
        client, http, _ = self.login()
        self.time.return_value = NOW + 3545
        next_token = jwt(NOW+7200, subject='second-user')
        http.replies.append((200, {'accessToken': next_token, 'refreshToken': 'second-refresh'}))
        client.login('second@example.invalid', 'second-synthetic-password')
        self.assertEqual(http.requests[-1].full_url, ORIGIN+IDENTITY+'/token/issue')
        self.assertIsNone(http.requests[-1].get_header('Authorization'))
        self.assertEqual(client.token, next_token)
        self.assertEqual(len(http.requests), 2)


if __name__ == '__main__':
    unittest.main()
