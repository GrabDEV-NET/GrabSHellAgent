# GrabSHellAgent and GrabKEYgen

Source code of two free SSH tools for Windows by [GrabDEV](https://grabdev.net/):

- **GrabSHellAgent**: an SSH agent for OpenSSH, Git, WinSCP and PuTTY (Pageant compatible). It signs logins and never hands
  out the private key. Optional confirmation before every use, passphrases only kept in memory for a chosen time, agent
  forwarding per key, and logging in on web sites with an SSH key through the browser extension.
- **GrabKEYgen**: creates Ed25519, ECDSA and RSA keys and converts them between OpenSSH and PuTTY (.ppk). One portable file.
- **Browser extension and bridge** (`extension/`, `src/Bridge`): signs the challenge of a web site with a key of the agent
  (`ssh-keygen -Y sign` format), after the user confirmed it.

Downloads (signed builds), documentation and support: https://grabdev.net/ · https://docs.grabdev.net/ ·
[wiki](https://github.com/GrabDEV-NET/GrabSHellAgent/wiki)

Browser extension: for Firefox the GrabSHellAgent setup offers the version signed by Mozilla; for Chrome and Edge it is in
the [Chrome Web Store](https://chromewebstore.google.com/detail/grabshellagent/gbmbjhophcgbipnikccchegkgcifjhak).

> [!NOTE]
> The source code is published here with the next release. Until then, the signed programs are available at
> https://grabdev.net/ and the documentation is in the [wiki](https://github.com/GrabDEV-NET/GrabSHellAgent/wiki).

## Layout

| Path | Content |
|---|---|
| `src/Keys` | library: agent protocol and key store, key tools, SSH signatures, texts in 24 languages, update check, settings |
| `src/Agent` | GrabSHellAgent (WPF) |
| `src/KeyGen` | GrabKEYgen (WPF) |
| `src/Bridge` | native messaging host between the browser extension and the agent |
| `src/Shared` | windows and helpers shared by the programs |
| `extension/` | browser extension for Firefox, Chrome and Edge |
| `legal/` | terms, privacy notes and third-party licenses shown in the programs |

GrabSHell, the SSH client, uses the same library but is not open source.

## Build

.NET 10 SDK, on Windows or on Linux/WSL (Windows targeting is enabled):

```sh
./build.sh            # → dist/GrabSHellAgent (agent + bridge), dist/GrabKEYgen.exe, dist/GrabSHellAgent-extension.zip
```

Builds of your own are not signed. The update check of a self-built program still looks at updates.grabdev.net and
offers the official, signed version; it verifies the signature with the public key in `src/Keys/Updates/UpdatePublicKey.cs`.

## License

Apache License 2.0, see [LICENSE](LICENSE) and [NOTICE](NOTICE). The names GrabDEV, GrabSHell, GrabSHellAgent and
GrabKEYgen and the logos are not covered by the license: please use other names for changed versions.

Contributions: see [CONTRIBUTING.md](CONTRIBUTING.md). Security issues: please write to info@grabdev.net instead of
opening a public issue, see [SECURITY.md](SECURITY.md).
