# For game makers

StickBridge shows up as two to four Xbox controllers. `UserInputService:GetGamepadState` gives you each of them. The Input Action System takes all gamepads as one, so it cannot tell them apart.

## The stick: controllers 1 and 2

| The stick | Arrives as |
|---|---|
| Left and right | 1, Thumbstick1 X |
| Forward and back | 1, Thumbstick1 Y. Forward is more |
| Twist | 1, Thumbstick2 X |
| Its lever | 1, Thumbstick2 Y. Forward is more |
| Hat | 1, DPad |
| Buttons 1 to 8 | 1: X, A, B, Y, L1, R1, L2, R2 |
| Buttons 9 and 10 | 2: A, B |
| Buttons 11 and 12 | 1: L3, R3 |
| Buttons 13 to 22 | 2: X, Y, L1, R1, R3, L3, L2, R2, DPadUp, DPadRight |
| Mouse side buttons, back and forward | 2: DPadDown, DPadLeft |

ButtonStart, ButtonSelect and the guide button are never used, because Roblox keeps them for itself. Everything else goes on what is free on controllers 2 to 4, and only the code below says where.

## Which device is which

Roblox only tells a game "Gamepad1". So when Roblox comes to the front, StickBridge sends a short code through its controllers, for one to three seconds. While it goes on, **all four DPad directions are down at once** on all of its controllers. Hold every control still then.

- One step lasts 80 ms. ButtonL2 changes between pulled and let go with every step. Read a step one frame after that change, when all of it has surely arrived.
- In each step every controller shows one byte: X, A, B, Y, L1, R1, L3, R3 are bits 0 to 7.
- **First step:** `0xA0 + 4 * index + (count - 1)`: which of StickBridge's controllers this one is, from 0, and how many there are. A real gamepad never shows it.
- **After that** the bytes of the message, one from each controller in turn.

The message:

| Bytes | What |
|---|---|
| 1 | How long it is, without the last byte |
| 1 | How many devices |
| for each device: 1 | Length of its name, plus 128 if it is the stick |
| | Its name, plain ASCII, 20 characters at most |
| 1, then 2 for each axis | How many axes. Then for each: its place, and its HID usage (0x30 X, 0x31 Y, 0x35 Rz, 0x36 slider, 0xBA rudder, 0xBB throttle...) |
| 1, then 1 for each button | How many buttons, plus 128 if the last four are a hat: forward, right, back, left. Then the place of each |
| 1 | Check: start with 0, then for every byte before it `check = (check * 31 + byte) % 251` |

A place is `16 * controller + what`, or 255 for one that did not fit. For an axis `what` is 0 Thumbstick1 X, 1 Thumbstick1 Y, 2 Thumbstick2 X, 3 Thumbstick2 Y, 4 L2, 5 R2. For a button it is X, A, B, Y, L1, R1, L3, R3, DPadUp, DPadRight, DPadDown, DPadLeft, L2, R2 from 0.

`src/code.txt` is a whole message for three devices to test with: one line for each step, and for each controller the buttons as XInput bits and `+` or `-` for L2.
