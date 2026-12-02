# Contributing

Thanks for your interest. The project is in an early stage, so please open an issue to discuss a
change before sending a large pull request.

## Ground rules

- **English only** in the repository: code, comments, commit messages, branch names, issues and pull requests.
- **No hardcoded UI text.** User-facing strings go into resource files so they can be translated.
- **Keep the core UI-free.** Projects under the core must not reference Avalonia.
- **Dependencies must be open source** with a license compatible with MIT (MIT, BSD, Apache-2.0,
  public domain, ...). Do not add packages that need a commercial license or a license key.
  Add every new dependency to [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md).
- **No real personal or financial data** in code, tests, screenshots or issues. Use fictional sample data.
- **Security issues:** do not open a public issue; see [SECURITY.md](SECURITY.md).

## Workflow

1. Fork and create a branch: `feature/<short-name>` or `fix/<short-name>`.
2. Keep commits focused; write messages in the imperative mood ("Add debt grid", not "Added").
3. Make sure `dotnet build` and `dotnet test` pass on your machine. New rules in `HomeCoffer.Domain` come with tests.
4. Open a pull request describing what changed and why.

By contributing you agree that your contributions are licensed under the MIT License.
