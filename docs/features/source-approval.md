# Institutional source approval

Open a document in the Knowledge source drawer to see the review status of its current version. An owner with Knowledge read and manage permissions can submit that version. A different user with current collection access and `Permissions.Knowledge.ReviewSource` can approve or reject it. Grant the review permission through the tenant role configuration. A tenant administrator reviewing a private collection needs access to that collection.

The owner and reviewer must act in direct sessions. An impersonated session can read the status of an accessible source. Submissions, decisions and withdrawals require the signed-in actor's own identity.

Submission does not change collection visibility, search ranking or document access. A shared or searchable source can be unsubmitted. The institutional approval displayed in the source drawer belongs only to the submitted version. Changes to its title or contents create a new version for the owner to submit. The owner may withdraw a submission or approval. An authorized reviewer may revoke an approval. Rejection and withdrawal are final for that version.

The API exposes the same operations under `/api/v1/knowledge/documents/{id}/versions/{documentVersion}/review`. Read the state with GET. Submit or withdraw with POST to `submit` or `withdraw`. Send `{"decision":"approve"}`, `{"decision":"reject"}` or `{"decision":"revoke"}` to `decision`. Review changes take the same tenant transaction lock as source replacements and grant changes. A stale version returns HTTP 409. Loss of source access hides the review along with the document.

The database retains the version and content hash, submitting actor and time, decision actor and time, and any withdrawal actor and time. It stores no document text in the review row. Earlier decisions remain available for operator audit while the document exists. Deleting the document or its collection cascades to the review rows. A backup follows the deployment’s retention and restoration policy. Review status does not grant the model, automation or a connector permission to act.
