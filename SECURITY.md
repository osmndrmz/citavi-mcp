# Security

## Reporting a vulnerability

Please do **not** report vulnerabilities as a public issue. Report them privately through
*Security > Report a vulnerability* in this repository. I usually reply within a week.

## What counts as a security problem

- Access to the bridge without a valid token or from an address other than `localhost`
- Executing code or reading files through the bridge or the MCP server beyond the documented functions
- Tampered packages or checksums in the releases

Known and documented limits of the bridge (for example that programs running under the same Windows account
can read `bridge.json`) are described in [docs/IT-INSTALLATION.md](docs/IT-INSTALLATION.md).

## Supported versions

Security fixes are provided for the latest version.
