# Vehicle Handling

A Wobbly Life mod that changes how vehicles drive and fly. Cars and motorcycles are harder to spin or tip over, planes lose speed in a climb and gain it in a dive, and you steer planes and helicopters without pointing the camera.

It's on once installed. Everything can be changed or switched off in the game: pause, **Mods**, **All worlds**, **Vehicle Handling**.

## What changes

**Cars, trucks, buses, quad bikes, go-karts**
- At speed, full steering turns the front wheels less, so the car follows the turn instead of spinning.
- A slide that keeps growing is held back. You can still slide with the handbrake.
- The body leans outward in turns.
- The brakes build up over a moment and stop you a bit later than before.

**Motorcycles** (motorbike, scooter, rocket bike, sewer bike)
- They lean into turns, and braking in a turn shouldn't spin them any more.
- They need more room to stop, most of all in a turn.

**Three-wheeler**
- It still wobbles and lifts a wheel, but steering alone shouldn't put it on its side on flat ground.

**Planes**
- Climbing costs speed and diving gains it. The controls get firmer as you go faster.
- Too slow, a plane sinks in a glide instead of falling out of the sky. The view shakes a little as a warning.
- Let go of the throttle and the plane keeps about half power. Hold the brake to cut the engine and glide down.
- Landing is up to you: ease off the descend key before you touch down, or the plane can explode. "Landing help" in the settings eases the descent for you; it's off by default.
- Wind and pushes from other mods carry a plane along for about a second.

**Helicopters**
- They fly as in the normal game. Only the steering and the camera change.

**Camera**
- It trails a little behind a turning vehicle. Set "Camera lag" to 0 for the game's own camera in cars.

## Aircraft controls

Looking around no longer steers. If you've changed your keys in the game, yours apply. The first three flights show the new keys on screen.

| Plane | Keyboard | Gamepad |
|---|---|---|
| Throttle / brake | W / S | Triggers |
| Turn | A / D | Left stick, left and right |
| Climb / descend | E / Q | Left stick, back / forward (can be inverted) |
| Look around | Mouse | Right stick |

| Helicopter | Keyboard | Gamepad |
|---|---|---|
| Forward / back | W / S | Left stick, forward and back |
| Turn | A / D | Left stick, left and right |
| Slide sideways | Shift + A / D | LB / RB |
| Up / down | E / Q | Triggers |
| Look around | Mouse | Right stick |

To steer with the camera as in the normal game, set **Steering** to "With the view", separately for planes and helicopters.

## Settings

One page, for all worlds. **Settings for** picks what the rows below it change: all vehicles, small vehicles, cars, heavy vehicles, motorcycles, the three-wheeler, planes or helicopters. A group follows "All vehicles" until you give it its own value.

- **Vehicle handling:** the main switch. Off puts back the game's own driving, flying and aircraft steering. The car camera has its own row, Camera lag.
- **Feel:** Light, Medium (the default) or Heavy. Cars and planes each have one.
- Below that: lean, braking, steering limit, tyre grip, handbrake grip and slide help for road vehicles; turn speed, climb and dive effect, stall and landing help for planes.

## Install

Install it with [CWAN](https://github.com/Wobbly-CWAN/CWAN), the Wobbly Life mod manager. It brings BepInEx and [ModdingToolkit](https://github.com/Wobbly-CWAN/ModdingToolkit) along.

By hand: install BepInEx (5 on Steam, 6 on Game Pass) and ModdingToolkit 0.9.0 or later, then unzip the release so you get `BepInEx/plugins/VehicleHandling/VehicleHandling.dll`. Game Pass takes the `-IL2CPP` zip.

## Online

Not everyone needs the mod. The host's game moves the vehicles, and each player's own game handles their camera and aircraft steering:

| Who has the mod | Driving and plane flight | New aircraft steering and camera |
|---|---|---|
| Only the host | Changed for everyone, with the host's settings | Only for the host |
| Only you, as a guest | The game's own | Yours |
| Both | Changed, with the host's settings | For each player who has it |

Tested online with two PCs on Steam. Not tried yet with a PC Game Pass player or host. When the host's PC is struggling, vehicles can jerk on the other players' screens; the normal game does that too. Please [report](https://github.com/Wobbly-CWAN/VehicleHandling/issues) anything odd.

## Limits

- For game 1.2, on Steam and PC Game Pass.
- While a script's game mode runs, cars and planes handle as in the normal game. The camera and aircraft steering carry on.
- On PC Game Pass it has been tested with one player. Playing online there hasn't been tried.
- Planes still explode when they hit something hard. Those rules are the game's.
- A motorcycle can still spin on very steep slopes or after a bad landing.
- The motorbike and the rocket bike can touch the ground with their underside in hard turns.
- A vehicle towing a trailer drives as in the normal game until you unhook it.
- Left alone: cars driven by the game, tanks, trailers, vehicles with a top speed of 35 mph or less, space vehicles, UFOs, drones, balloons, and aircraft from other mods.
- If another mod changes how planes fly, only one of them does it. Pick which one in Mods, Modding Toolkit, "Plane flight".
- Not tested yet: split-screen and air races. Gamepads have had little testing.
- If a game update changes something the mod needs, that part switches off, says so in the BepInEx log, and the game's own handling is back.

## Removing the mod

It saves nothing in your worlds. Remove it and vehicles handle as in the normal game.

## For developers

`dotnet build VehicleHandling/VehicleHandling.csproj -c Release` builds the mod; no game files needed. `dotnet run --project VehicleHandling.Tests` runs the tests of the driving and flight formulas (.NET 10). `VehicleHandlingSelfTest/` is an in-game smoke test for ModdingToolkit's self-test runner and isn't part of the release.
