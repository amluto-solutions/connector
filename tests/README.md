# Tests

You need Windows 11, the .NET 10 SDK and OpenVPN 2.7 or later.

| Test | What it does |
|---|---|
| `dotnet run --project tests/CoreTests -c Release` | Quick tests, without a connection |
| `dotnet run --project tests/WindowTests -c Release -- <empty folder>` | The windows from the inside; saves pictures |
| `dotnet run --project tests/CoreTests -c Release -- spike/out` | Real connections to the test server below |
| `pwsh tests/ui-check.ps1 -Work <empty folder>` | Uses the app like a person; needs the test server |
| `pwsh tests/setup-check.ps1 -Setup <setup.exe> -Work <empty folder>` | Installs, updates and removes |

Use a folder that holds nothing else for `<empty folder>`: the tests delete what is in it.

The test server runs in Docker, only on your PC, with a made-up user. It makes new keys at each start and writes its profiles to `spike/out`:

```powershell
docker build -t amluto-vpn-test spike/docker
docker run -d --rm --name amluto-vpn-test --cap-add NET_ADMIN -p 127.0.0.1:11940:1194 -p 127.0.0.1:11941:1195 -v "${PWD}/spike/out:/out" amluto-vpn-test
```

Stop it with `docker stop amluto-vpn-test`.
