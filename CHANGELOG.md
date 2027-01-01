# Changelog

## 1.2.0 (unreleased)

- While a script's game mode is running, cars and planes handle as in the normal game, so a race is the same on every host. Your camera and aircraft steering stay as you set them. Afterwards your handling is back by itself.
- A game mode can leave Vehicle Handling on.
- Needs ModdingToolkit 0.9.0. CWAN updates it for you.

## 1.1.1

- Now on PC Game Pass too (game version 1.2). Game Pass takes the `-IL2CPP` zip.
- Playing online on Game Pass hasn't been tried yet.
- Vehicles drive and fly as in 1.1.0.

## 1.1.0

- Needs ModdingToolkit 0.6.0, which also fixes the car camera at high frame rates. In CWAN, press Update all and Apply. If a mod still offers an update, do it once more.
- When something pushes a plane in the air, a gust from another mod for example, the plane is now carried along for about a second. Before, it shrugged most pushes off.
- When another mod picks up your car, motorcycle or plane and says so, Vehicle Handling leaves it alone until it lets go.
- If you have two mods that change how planes fly, you can choose which one does it: Mods, Modding Toolkit, "Plane flight".
- Without other mods pushing you around, everything drives and flies as in 1.0.1.

## 1.0.1

- When a tornado from the Disasters mod throws your plane or helicopter, the view no longer spins with it.

## 1.0.0

- First release, for game 1.2 on Steam.
- Cars, trucks and small vehicles: less steering at speed, help against growing slides, a softer brake and handbrake, and the body leans in turns.
- Motorcycles lean into turns and can brake in them. The three-wheeler no longer tips from steering alone on flat ground.
- Planes slow down in a climb, speed up in a dive and glide when too slow, with optional landing help.
- Planes and helicopters are steered with keys or the left stick instead of the camera. The old way is still in the settings.
- A softer camera behind cars, planes and helicopters.
- One settings page, with Light, Medium and Heavy feels and separate values for each group of vehicles.
- Online, the host's game decides how vehicles drive and fly. Not tested on two PCs yet.
