# Security Policy

## Supported Versions

Security fixes are provided for the latest released version of each Transitio package (Transitio.Mapper, Transitio.Dependency, Transitio.Validation, Transitio.Mediator, Transitio.Assertions, Transitio.Logging, Transitio.Resilience, Transitio.Office). Please upgrade to the latest version before reporting an issue.

## Reporting a Vulnerability

**Please do not report security vulnerabilities in public issues, discussions or pull requests.**

Report privately using either option:

1. **GitHub private vulnerability reporting** (preferred): go to the [Security tab](https://github.com/Transitio/Transitio/security/advisories/new) of this repository and choose **Report a vulnerability**
2. **Email**: [INSERT SECURITY CONTACT EMAIL]

Please include:

- The affected package and version
- A description of the vulnerability and its potential impact
- Steps to reproduce, ideally with a minimal code sample or proof of concept
- Any suggested fix or mitigation, if you have one

## What to Expect

- **Acknowledgement** within 5 business days
- **Assessment** of the report and an update on whether it is accepted or declined, with reasoning
- **Fix and release** for accepted reports, coordinated with you on timing
- **Credit** in the release notes and advisory, unless you prefer to remain anonymous

This is an independently maintained project, so response times are best effort.

## Disclosure

Please give us a reasonable chance to release a fix before disclosing the issue publicly. Once a fix is available, we will publish a GitHub security advisory describing the issue and the affected versions.

## Scope

In scope: vulnerabilities in the code published in this repository and its NuGet packages.

Out of scope: issues in third-party software or the .NET runtime itself (please report those to their maintainers), and problems caused by misconfiguration in your own application.
