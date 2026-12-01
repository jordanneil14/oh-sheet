# Oh Sheet! relay

Matches room codes to phones and passes messages between them. No game logic and nothing stored; rooms live in
memory. See docs/spec.md, "Multiplayer and backend".

## Run it locally

```powershell
dotnet run --project src/OhSheet.Relay --launch-profile relay
```

It listens on port 5280. Debug builds of the app use it by default (`localhost` on Windows, `10.0.2.2` from the
Android emulator); a phone on the same Wi-Fi needs the PC's address in Settings.

## Host it on Fly.io

About $2–3 a month on the smallest machine, less while it's stopped. You need a Fly.io account and `flyctl`.

1. From this folder: `fly launch --no-deploy` (keep the existing fly.toml; note the app name it gives you).
2. `fly deploy --ha=false`. **Exactly one machine:** rooms are kept in memory, so two machines would split them.
3. Check `https://<app-name>.fly.dev/health` says "ok".
4. Put `https://<app-name>.fly.dev/relay` in `RelayAddress.Hosted` in the app (done: the live relay is
   `https://oh-sheet-relay.fly.dev/relay`). Release builds always use it; debug builds use the one on your PC unless
   that address is entered in Settings.

To raise the minimum app version (after changing the room messages), bump `RoomProtocol.Version` in
src/OhSheet.Rooms and set it here: `fly secrets set Relay__MinAppVersion=<n>`, or change appsettings.json and deploy.

## What it keeps

Daily totals of rooms opened and games finished, for 30 days, at `/stats`. Nothing that identifies a room or a
player. The logs say only how many rooms are open.
