# Private file delivery

Protected Files metadata and bytes use the authenticated API. A private download descriptor returns an API path and marks it as requiring authorization. The content request checks the current tenant, caller and owning feature's read policy again, and serves available bytes with private no-store caching and no HTTP body capture. The same route reads from local storage and S3. Existing public and legacy public paths continue to serve their declared public content.

Managed Chat attachments are linked by file asset ID. Historical records with only a stored URL have no verified asset identity and render without a link. Managed rows resolve against current permissions and do not fall back to a stored URL. A client opening a private file performs the authenticated content request. Revocation affects later reads and cannot recall bytes already delivered to a browser.

## Upgrade boundary

Deploy the API and updated dashboard together. Existing local storage keys and files are retained. The private web-root namespace is excluded from application static delivery when storage services are registered. Keep reverse-proxy private-path denials in place until the exact deployment has passed private and public route checks. Keep private objects outside separately served mounts, aliases and web servers. Review old local files whose storage keys do not identify a reliable visibility namespace before running any migration.

A running S3 installation may already have issued private object URLs. Drain older API versions, then invalidate prior signing credentials in the target store or allow the verified configured lifetime to elapse before treating revocation as enforced. Treat previously issued uploads separately during a cutover. Verify that the store allows anonymous reads only for intended public keys. Avoid recording signing URLs in logs. Do not switch a populated local installation to S3 by editing only its provider setting. Inventory keys and bytes, quiesce writers, verify copied bytes and isolate the rollback data and credentials.

Validate protected attachment and inline reads, denial to another tenant or user, denial after revocation or deletion through a previously returned path, and retention of public and legacy public reads. Verify Chat history, pinned messages, search, replies and live messages with current access. Verify Local and S3 separately on the exact deployment and include populated backup/restore.
