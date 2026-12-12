# Reporting a security concern

Contact the repository owner or maintainers through your established private project channel. If you lack a private contact, ask the person who granted access for a confidential introduction. Avoid public issues, screenshots and shared logs containing sensitive details.

Include the affected version or commit, component, expected permission boundary, observed impact and a sanitized description. Omit credentials, institutional documents and personal data. Coordinate disclosure privately. If a credential may have been exposed, notify its operator promptly for revocation.

## Scope and evidence

Review tenant isolation, roles, source grants and document revisions across search, generation, saved conversations and workflow results. Check retained copies and audit storage after access changes. Treat uploaded content and model output as untrusted. Keep development credentials and sample data out of production.

The [security review](docs/security-review.md) records historical findings and their scope. Consult [known limitations](KNOWN-LIMITATIONS.md) and verify fixes against the exact deployed version. Source inspection alone cannot establish runtime isolation or erasure.
