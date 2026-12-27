# Security

## Report a problem

Email **security@amluto.com** with what you found, the version of Amluto Connector and OpenVPN, and how to repeat it. Do not open a public issue, and do not send passwords, keys or profiles.

We answer within 5 working days, keep you informed, and name you in the release notes if you want.

Problems in OpenVPN itself go to the OpenVPN project: https://openvpn.net/security-policy/

## How the app protects you

- A saved password is encrypted with Windows DPAPI for your Windows account. Saving is your choice, and a profile can forbid it.
- One-time codes are never written to disk or to the log.
- The link to OpenVPN stays inside the PC, has a new random password for each connection, and the app checks which program answers before it sends anything.
- The app warns you before it uses a profile that can run programs.
- The app runs with normal user rights. It never needs an administrator.

It does not protect against a program that already runs as you, or against an administrator of the PC.

The full design is in [docs/security-design.md](docs/security-design.md).
