# Contributing

Thanks for helping with Gothelper ([github.com/Maremic/gothelper](https://github.com/Maremic/gothelper)). Gothelper is the product; Abyssa is its default character (skin), so please give new characters their own names. The project is in early alpha, so please open an issue before starting a larger change.

## Workflow

1. Fork [Maremic/gothelper](https://github.com/Maremic/gothelper) and create a branch for one topic.
2. Make the change and add or update a test for any change in behaviour.
3. Open a pull request that says what changes, why, and how you checked it.

## No personal data, no secrets

This is a hard rule for code, comments, documentation, tests, screenshots and commit messages:

- **No personal data:** names of real people, e-mail addresses, user names, paths with your account name, company names or internal hostnames. Use neutral examples such as `example.com`, `/home/user/project` or "Jane".
- **No secrets:** tokens, API keys, passwords, private keys, session transcripts, logs or database dumps. Test values that look like keys must be obviously fake and assembled from parts.

Set a commit e-mail you are happy to publish (for example your GitHub `noreply` address).

If a secret is committed by mistake, revoke it first; removing it from history is not enough.

## Pre-commit hook

The hook in `tools/git-hooks/pre-commit` scans staged changes with [gitleaks](https://github.com/gitleaks/gitleaks). Install gitleaks, then enable the hook in your clone:

```bash
git config core.hooksPath tools/git-hooks
```

Without gitleaks the hook only prints a warning and lets the commit through. For a false positive, add a narrow exception to `.gitleaks.toml`.

## Tests

The Python checks live in `tests/*.py` and need Python 3.8+ (CI uses 3.12).

```bash
python3 -m unittest discover -s tests -p "test_*.py"   # unit tests
python3 tests/base_check.py                            # standalone check, run the same way for tests/*_check.py
```

`tests/test_mirror.py` also needs `playwright` and `Pillow` with a Chromium build. The C# checks in `tests/*.cs` need Windows; build the application with `windows\Spustit.cmd /build`.

Changing a desktop control tool or its description? Run the small benchmark before and after: `python3 tools/plocha_zkouska.py spustit` (needs Windows, a running Abyssa with full desktop control, and tokens; see [docs/zkouska-plochy.md](docs/zkouska-plochy.md)). It opens its own window with made-up data.

## Code

- The application is C#/WPF compiled with the .NET Framework 4 compiler, so no newer language features. A new `.cs` file must be added to `windows/Spustit.cmd`.
- The connector is plain Python without required third-party packages.
- New artwork needs its author and licence recorded in [ASSETS.md](ASSETS.md) and, for third-party work, in [NOTICE](NOTICE).

## Licence

Contributions of code are accepted under the [Apache License 2.0](LICENSE); contributions of original artwork, including new skins, under [CC BY 4.0](https://creativecommons.org/licenses/by/4.0/). Add `autor = …` and `licence = CC BY 4.0 (https://creativecommons.org/licenses/by/4.0/), viz ASSETS.md` lines to the `skin.txt` of a new skin. Contributed skins stay free and in this repository.

Abyssa and the premium skins (wizard, witch, necromancer, knight) are not in this repository: they ship only in the official build under the [Gothelper Premium Art License](LICENSE-ART.md). Please do not commit them or derivatives of them; `tests/premium_art_check.py` and `.gitignore` guard against it (the list lives in `tools/premium_art.py`). The app must keep working without them: it falls back to the first available free skin.
