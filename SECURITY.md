# Security Policy

## Supported Versions

| Version | Supported          |
| ------- | ------------------ |
| 1.x     | :white_check_mark: |

## Reporting a Vulnerability

If you discover a security vulnerability in XRay, please report it responsibly:

1. **Do not** open a public issue
2. Email the maintainer directly or use GitHub's private vulnerability reporting
3. Include:
   - Description of the vulnerability
   - Steps to reproduce
   - Potential impact
   - Any suggested fixes (optional)

We aim to respond within 48 hours and will work with you to understand and address the issue.

## Security Considerations

XRay processes arbitrary files, which carries inherent risks:

- **Archive extraction**: Includes zip-bomb protection (configurable limits on file count and total size)
- **Path traversal protection**: Archive entry names are sanitized using `Path.GetFileName()` to strip directory components, preventing `../` attacks from escaping the temp extraction directory
- **SQL injection protection**: All database queries in ResultStore use parameterized queries (`AddWithValue()`) - no string concatenation for user data
- **Read-only database mode**: When inspecting SQLite files, DatabaseExtractor opens them with `Mode=ReadOnly` to prevent any modifications
- **File size limits**: Configurable via `ExtractionOptions.MaxBytes`
- **Timeout protection**: Operations timeout after configurable duration
- **No code execution**: XRay reads and parses files but does not execute embedded code

## Best Practices

When using XRay on untrusted files:

1. Run in a sandboxed environment when possible
2. Set conservative limits for archive extraction
3. Use metadata-only mode (`-m metadata`) for initial inspection
4. Monitor resource usage for batch operations
