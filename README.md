# StickBridge

Lets Roblox games feel your flight stick, throttle quadrant and rudder pedals, and your mouse's side buttons.

Roblox only listens to keyboards, mice and gamepads. StickBridge runs beside it on your Windows PC, reads your flight controls, and passes them on as virtual Xbox controllers. There is nothing to bind here: it asks each device what its axes are.

## Use it

1. Download the zip from [Releases](https://github.com/ONDER1E/StickBridge/releases), unpack it and start `StickBridge.exe`. It is not signed, so Windows may warn about an unknown program: "More info", then "Run anyway". Or [build it yourself](#build-it-yourself). The first time it asks for **ViGEmBus**, a free driver that makes virtual controllers, and opens its page. Install it once.
2. Plug in your flight controls. The stick is ticked by itself. **Tick everything else you want to use:** it all works at the same time.
3. Go to Roblox. Leave the window open while you fly.

Close the window and everything it made is gone again.

| In the window | What it does |
|---|---|
| Ticks | Which devices are passed on, all at the same time. It remembers them |
| Set as main stick (the others keep working) | Only needed if it guessed wrong. The main stick is the one that games take for roll and pitch at first |
| Send the names to the game again | For games that show the names of your devices, if they missed them |

## Good to know

- Windows has room for **four** Xbox controllers. StickBridge packs several devices onto them: 20 axes and over 50 buttons. A real Xbox controller takes one of the four.
- Each device keeps its places, so what you set in a game still fits after you unplug something.
- **Tested with** the Thrustmaster T.A320 Pilot (TCA Sidestick). Other sticks, quadrants and pedals should work, but nobody has tried them yet. Please open an issue and say how it went.
- Roblox has not said whether it allows virtual controllers. We found no reports of bans, but use it at your own risk.
- Do not run it together with x360ce or another program like it, or games get every movement twice.
- It sends nothing over the internet and changes nothing in Roblox. Only the driver's installer asks for administrator rights. It keeps one small file: `%APPDATA%\StickBridge\devices.txt`.

## Build it yourself

With the compiler that is already in Windows, so there is nothing to install:

```powershell
powershell -ExecutionPolicy Bypass -File build.ps1          # makes out\StickBridge.exe
powershell -ExecutionPolicy Bypass -File build.ps1 -Test    # runs the tests
```

Making a Roblox game? [For game makers](docs/for-game-makers.md) says what arrives where.

## Licence

The source is open to read, use and change for personal, educational and non-commercial purposes. Selling it, using it commercially or distributing it is not allowed. The exact words are in [LICENSE](LICENSE). The driver's interface comes from ViGEmClient, see [NOTICE.txt](NOTICE.txt).
