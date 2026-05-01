# CLAUDE.md

This file provides guidance to Claude Code (claude.ai/code) when working with code in this repository.

## Project Overview

Unity 6 (6000.3.9f1) project for a Live2D character ("BathBomb" / バスボムラフテスト) with keyboard-controlled eye movement. Uses the Live2D Cubism SDK for Unity and Unity's new Input System.

## Build & Run

This is a Unity project — open it in **Unity 6000.3.x** via Unity Hub. There is no CLI build pipeline configured. The solution file is `BombLive2D.slnx`.

## Architecture

All custom scripts live in `Assets/Scripts/`. The project has only two custom MonoBehaviours:

- **`BathBombController`** — Attach to the Live2D model GameObject. Full keyboard control of all model parameters plus automatic idle motion (breathing, hair sway, auto-blink, body sway). Uses `LateUpdate()` to write Cubism parameters after the SDK's `Update()` pass.
- **`Live2DCameraSetup`** — Attach to Main Camera. Configures an orthographic camera pointed at the Live2D model and enables mouse-drag panning.

Both scripts use `LateUpdate()` / `Update()` timing — `LateUpdate` is required for the eye controller because Live2D Cubism updates parameters during `Update`.

## Key Paths

- `Assets/Live2D/Cubism/` — Live2D Cubism SDK (vendored, do not modify)
- `Assets/Live2D/Models/BathBomb/` — Live2D model assets (.moc3, .model3.json, texture)
- `Assets/Scenes/SampleScene.unity` — Main scene
- `Packages/manifest.json` — Unity package dependencies

## Conventions

- Comments and UI labels are in Japanese
- Uses Unity's new Input System (`UnityEngine.InputSystem`), not the legacy `Input` class
- Live2D parameter IDs follow Cubism conventions (e.g. `ParamEyeBallX`, `ParamEyeBallY`)
