# Contributing

Thank you for your interest. Bug reports, translation fixes and ideas are welcome as
[issues](https://github.com/GrabDEV-NET/GrabSHellAgent/issues). For security problems see [SECURITY.md](SECURITY.md).

## How this repository works

This repository is published from the GrabDEV source tree with every release (one commit per release). Pull requests
are welcome, but they are not merged here directly: we carry the change over into the source tree, and it comes back
with the next release. You are named in the release notes and in the commit.

## Pull requests

- Keep a pull request to one topic and describe what it changes and why.
- Build with `./build.sh` (.NET 10 SDK) before sending it.
- Texts shown in the programs live in `src/Keys/Localization/Languages/<lang>.json`; add new keys to all languages
  (English is fine as a placeholder).
- By sending a pull request you agree that your contribution is licensed under the
  [Apache License 2.0](LICENSE) (section 5), like the rest of the code.

## Names and logos

The names GrabDEV, GrabSHell, GrabSHellAgent and GrabKEYgen and the logos are not covered by the license. Forks and
changed versions need other names and icons.
