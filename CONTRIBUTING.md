# Contributing to Transitio

Thanks for your interest in contributing! Transitio is a family of lightweight, dependency-light .NET libraries, and contributions of all sizes are welcome: bug reports, documentation fixes, new tests, and code.

## Table of Contents

- [Ways to Contribute](#ways-to-contribute)
- [Reporting Bugs](#reporting-bugs)
- [Requesting Features](#requesting-features)
- [Development Setup](#development-setup)
- [Making Changes](#making-changes)
- [Coding Guidelines](#coding-guidelines)
- [Tests](#tests)
- [Documentation](#documentation)
- [Pull Requests](#pull-requests)
- [License](#license)

---

## Ways to Contribute

- Report a bug or unexpected behavior
- Suggest a feature or improvement
- Improve the docs or the [wiki](https://github.com/Transitio/Transitio/wiki)
- Add or improve tests
- Fix an issue or implement a feature

For anything larger than a small fix, please open an issue first so we can agree on the approach before you invest time in it.

---

## Reporting Bugs

Before opening an issue, check the [existing issues](https://github.com/Transitio/Transitio/issues) to see whether it has already been reported.

A good bug report includes:

- The package and version (for example, `Transitio.Mapper 1.3.0`)
- The target framework and OS (net8.0 or net10.0)
- A minimal code sample that reproduces the problem
- What you expected to happen and what actually happened
- Any exception message and stack trace

---

## Requesting Features

Open an issue describing the problem you're trying to solve, not only the solution you have in mind. Explain the use case, and how you work around it today if you do. Transitio aims to stay small and focused, so a feature may be declined if it adds a dependency or complexity that doesn't fit the library's scope.

---

## Development Setup

**Prerequisites**

- [.NET SDK](https://dotnet.microsoft.com/download) with support for net8.0 and net10.0
- Git

**Get the code**

```
git clone https://github.com/<your-username>/Transitio.git
cd Transitio
dotnet restore
dotnet build
dotnet test
```

Fork the repository first, then clone your fork. All tests should pass before you start making changes.

---

## Making Changes

1. Fork the repo and create a branch from `main`:

   ```
   git checkout -b fix/short-description
   ```

2. Make your changes, keeping each commit focused
3. Add or update tests that cover your change
4. Update the relevant docs (see [Documentation](#documentation))
5. Run the full build and test suite locally
6. Push your branch and open a pull request against `main`

Suggested branch prefixes: `fix/`, `feature/`, `docs/`, `test/`.

---

## Coding Guidelines

- Target **net8.0** and **net10.0**; don't use APIs that break either
- Follow the style of the surrounding code, and respect any `.editorconfig` in the repo
- Keep the public API small and consistent with the other Transitio packages
- **Avoid new dependencies.** Packages are intentionally standalone, so don't add a dependency on another Transitio package or a third-party library without discussing it in an issue first
- Document public types and members with XML doc comments
- Don't introduce breaking changes to the public API without prior discussion

---

## Tests

- Every bug fix should come with a test that fails without the fix
- Every new feature should come with tests covering its main behavior and edge cases
- Run the whole suite before submitting:

  ```
  dotnet test
  ```

---

## Documentation

Docs live in two places:

- The [`docs/`](https://github.com/Transitio/Transitio/tree/main/docs) folder in the repo
- The project [wiki](https://github.com/Transitio/Transitio/wiki)

If your change affects behavior or the public API, update the relevant page. Add a line to the [Changelog](https://github.com/Transitio/Transitio/blob/main/CHANGELOG.md) describing the change.

---

## Pull Requests

A good pull request:

- Has a clear title and a short description of what changed and why
- Links the issue it addresses (for example, `Fixes #123`)
- Is focused on one change, since smaller PRs are reviewed faster
- Includes tests and doc updates where relevant
- Passes the build and all tests

Maintainers may ask for changes before merging. Please be patient, as this is an independently maintained project.

---

## License

By contributing, you agree that your contributions will be licensed under the [MIT License](https://github.com/Transitio/Transitio/blob/main/LICENSE.txt).
