# Changelog

## 1.1.0

- No more full setup with OpenVPN inside. The website shows how to get OpenVPN.
- Add a profile from a web link: `https://…` or `openvpn://import-profile/https://…`. The app never saves the link.
- A Windows user who is not an administrator can use the app. Before, OpenVPN refused the profile. The app now explains this, and an administrator can allow the user one time.
- In a rare case the app stayed at "Connecting…" with no end. It now continues after 2 seconds.
- After a change of network, for example from Wi-Fi to a phone hotspot, the app stayed at "Connecting again…" with no end. It now sees the change in about 2 seconds, and connects on the new network. If your VPN uses one-time codes, it asks for a new one.
- After a drop, a change of network or sleep, the app asks for a new code directly. Before, the used code went to the server again. The server refused it, and could then block the next good code for too many tries.
- "Stay on top until connected" also works when the VPN connects again. Before, it worked only for the first connection, and sometimes not after a start.
- The small window stays open while it asks for a code.
- Only one window shows at a time. When the app is open, a click on the task tray icon brings it to the front, and the small window stays closed. When the app is closed, you get the small window.
- A screen reader says a new state of the VPN and each error. Before, the app stayed silent.
- The windows fit on a small screen, or at a scale of 200 %.
- Setup closes a copy of the app that runs from another folder, such as the portable version. Before, that old copy opened again after the setup.

## 1.0.0

The first public version.

- Connect and disconnect with one switch, in the window or in the task tray
- One-time codes: joined to the password, sent on their own, or asked for by the server
- The logo shows the state: grey, amber, green or red
- Import by drag and drop, duplicates, order, export and backup
- Change the server address, or which internet traffic uses the VPN, without editing the profile
- Connection details, a 30-day history and a log that can hide names and addresses
- A warning before a profile can run programs or write files
- 38 languages in the app, the setup and the website
- Light and dark, start with Windows, automatic connection
- Setup without an administrator, a full setup with OpenVPN inside, and a portable version
