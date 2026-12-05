import type { Page, Route } from "@playwright/test";
import { mockJsonResponse } from "./api-mocks";
import { fakeJwt, TEST_USER } from "./auth-seed";

/**
 * A profile body that satisfies the topbar avatar + settings/profile read.
 * Matches the runtime UserDto shape the dashboard expects.
 */
export const DEFAULT_PROFILE = {
  id: "u-test-1",
  userName: "alice",
  email: "alice@acme.com",
  firstName: "Alice",
  lastName: "Nguyen",
  phoneNumber: "",
  isActive: true,
  emailConfirmed: true,
  twoFactorEnabled: false,
  imageUrl: null,
} as const;

/** Basic-role grants behind the shell's own queries. */
export const SHELL_PERMISSIONS = [
  "Permissions.Notifications.Inbox.View",
  "Permissions.Chat.Channels.View",
  "Permissions.Billing.View",
];

/**
 * Mock every API call the authenticated AppShell fires on load so any
 * protected page can be visited in isolation without hanging on the
 * topbar's notification/chat badges or the SSE/realtime providers.
 *
 * ORDERING: Playwright matches the MOST RECENTLY registered route first.
 * We register broad globs first and the more-specific ones last. Callers
 * register their page-specific mocks AFTER calling this, so those win over
 * these defaults (e.g. a chat spec can return real channels).
 */
export async function installShellMocks(page: Page): Promise<void> {
  // Lowest-priority guard: unmocked API calls must not silently succeed or hit a real backend.
  // They are logged and fail explicitly so missing contracts surface in tests.
  await page.route("**/api/v1/**", async (route: Route) => {
    const request = route.request();
    const message = `[shell-mocks] Unexpected API request: ${request.method()} ${request.url()}`;
    console.warn(message);
    await route.fulfill({
      status: 501,
      headers: { "Content-Type": "application/problem+json" },
      body: JSON.stringify({
        type: "about:blank",
        title: "Unexpected mocked request",
        status: 501,
        detail: message,
      }),
    });
  });

  // Long-lived realtime transports — abort so they neither keep the network
  // busy nor spew reconnect noise. The shell simply shows an "offline" dot.
  await page.route("**/api/v1/sse/**", (r: Route) => r.abort());
  await page.route("**/negotiate**", (r: Route) => r.abort());
  await page.route("**/api/v1/realtime/**", (r: Route) => r.abort());

  // Notifications — register the list glob first, then the more specific
  // unread-count (so the count request resolves to a number, not []).
  await mockJsonResponse(page, "**/api/v1/notifications**", []);
  await mockJsonResponse(page, "**/api/v1/notifications/unread-count**", 0);

  // Topbar chat unread badge.
  await mockJsonResponse(page, "**/api/v1/chat/channels**", []);

  // Profile + permissions. The default grants match the Basic role and are
  // the ones the shell's own queries need (topbar badges, overview usage);
  // without them those queries never fire. Permission-gated specs re-mock
  // this route with the exact grants they need.
  await mockJsonResponse(page, "**/api/v1/identity/profile", DEFAULT_PROFILE);
  await mockJsonResponse(page, "**/api/v1/identity/permissions", SHELL_PERMISSIONS);

  // Token refresh: tests seed an authenticated session with a static JWT.
  // If any request races into a real 401/refresh flow, return a valid
  // refreshed token so the session is not accidentally cleared. Specs that
  // exercise refresh explicitly register a more specific mock after this.
  await page.route("**/api/v1/identity/token/refresh", async (route: Route) => {
    if (route.request().method() !== "POST") {
      await route.fallback();
      return;
    }

    let payload: Record<string, unknown> = {
      sub: TEST_USER.sub,
      email: TEST_USER.email,
      given_name: TEST_USER.firstName,
      family_name: TEST_USER.lastName,
      name: `${TEST_USER.firstName} ${TEST_USER.lastName}`.trim(),
      tenant: TEST_USER.tenant,
      permissions: [],
    };

    try {
      const raw = route.request().postData();
      const body = raw ? (JSON.parse(raw) as { token?: string }) : undefined;
      const token = body?.token;
      if (token && token.split(".").length === 3) {
        const b64 = token.split(".")[1].replace(/-/g, "+").replace(/_/g, "/");
        const padded = b64 + "=".repeat((4 - (b64.length % 4)) % 4);
        const decoded = JSON.parse(Buffer.from(padded, "base64").toString("utf8")) as Record<string, unknown>;
        payload = { ...decoded };
      }
    } catch {
      // fall back to default payload
    }

    payload.exp = Math.floor(Date.now() / 1000) + 3600;
    payload.iat = Math.floor(Date.now() / 1000);

    await route.fulfill({
      status: 200,
      headers: { "Content-Type": "application/json" },
      body: JSON.stringify({
        token: fakeJwt(payload),
        refreshToken: "fake-refresh-token",
        refreshTokenExpiryTime: new Date(Date.now() + 86400_000).toISOString(),
      }),
    });
  });

  // Tenant status drives the global expiry/grace banner mounted in the
  // AppShell. Default to a healthy, far-future tenant so the banner stays
  // hidden; specs that exercise the banner override this after the call.
  await mockJsonResponse(page, "**/api/v1/tenants/me/status**", {
    id: "acme",
    name: "Acme Corp",
    isActive: true,
    validUpto: new Date(Date.now() + 365 * 24 * 60 * 60 * 1000).toISOString(),
    hasConnectionString: false,
    adminEmail: "admin@acme.com",
    issuer: null,
    plan: "Scale",
    expiryState: "Active",
    graceEndsUtc: new Date(Date.now() + 372 * 24 * 60 * 60 * 1000).toISOString(),
  });

  // Overview/shell billing defaults to avoid catch-all `{}` causing runtime errors.
  await mockJsonResponse(page, "**/api/v1/billing/usage**", []);
  await mockJsonResponse(page, "**/api/v1/billing/subscriptions/me**", null);
}

/** Build a Playwright-shaped paged response body. */
export function paged<T>(items: T[], overrides: Partial<{ pageNumber: number; pageSize: number; totalCount: number; totalPages: number }> = {}) {
  const pageSize = overrides.pageSize ?? 20;
  const totalCount = overrides.totalCount ?? items.length;
  return {
    items,
    pageNumber: overrides.pageNumber ?? 1,
    pageSize,
    totalCount,
    totalPages: overrides.totalPages ?? Math.max(1, Math.ceil(totalCount / pageSize)),
    hasPrevious: (overrides.pageNumber ?? 1) > 1,
    hasNext: (overrides.pageNumber ?? 1) < (overrides.totalPages ?? Math.max(1, Math.ceil(totalCount / pageSize))),
  };
}
