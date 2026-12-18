# Robot Assembly Simulator

**A 3D robot workshop for robotics education, built with Unity.**

Players walk around a sunlit maker's basement, build two real open-source robots part by part, and then test them: they move the SO-101 robot arm joint by joint, and they drive a line follower on a track they design themselves. An in-game guide book explains what every part does, so children can learn how robots work without buying a kit or breaking anything.

[![Unity](https://img.shields.io/badge/Unity-6000.3.28f1-000000?logo=unity)](https://unity.com/releases/editor/whats-new/6000.3.28)
[![Render pipeline](https://img.shields.io/badge/URP-17.3.0-2196F3)](https://docs.unity3d.com/Packages/com.unity.render-pipelines.universal@17.3/manual/index.html)
[![Platforms](https://img.shields.io/badge/platform-Windows%20%7C%20WebGL-4CAF50)](#building)
[![Play online](https://img.shields.io/badge/play-itch.io-FA5C5C?logo=itchdotio&logoColor=white)](https://farelhasudungan.itch.io/robot-assembly-simulator)

<p align="center">
  <img src="Assets/Robot/SO101/GuideImages/_Cover.png" alt="SO-101 robot arm" width="300">
  &nbsp;&nbsp;
  <img src="Assets/Robot/Gruzik/GuideImages/_Cover.png" alt="Line follower robot" width="300">
</p>

> Final project for the Computer Graphics course (Class E, Group 2), Department of Informatics, Institut Teknologi Sepuluh Nopember, 2026.

## Contents

- [Why this project](#why-this-project)
- [Features](#features)
- [Controls](#controls)
- [Getting started](#getting-started)
- [Building](#building)
- [Project structure](#project-structure)
- [Editor tools](#editor-tools)
- [Computer graphics concepts](#computer-graphics-concepts)
- [Team](#team)
- [Credits and licenses](#credits-and-licenses)

## Why this project

Robotics is a good way to get children interested in science and engineering, but getting started is hard. Real kits with servos, motor drivers and circuit boards are expensive, parts can break or be wired the wrong way, and most schools do not have a robotics lab. Without hands-on practice, ideas such as joints, sensors and part dependencies stay abstract.

Robot Assembly Simulator puts that hands-on practice in a free program that runs on Windows and in a web browser.

## Features

### Two robots to build

| Robot | Parts | After it is built |
| --- | --- | --- |
| **SO-101 robot arm** (TheRobotStudio) | 17 steps: 11 printed parts and 6 servos | Joint Test Bench: move each joint with a slider |
| **Line follower** (GRUZIK 2.0 light) | 10 parts | Drive it on a custom track in run mode |

### Assembly

- Pick, rotate (in 15° steps) and snap every part into its socket on the workbench.
- Parts must follow the real build order. A part whose parent is not placed yet is rejected.
- **Guided Blueprint Ghost:** a translucent green or red silhouette shows where the held part goes and whether it fits.
- **Hint** highlights the next part on the Parts Bench.
- **Blueprint Drawer** lists every step with its status and a progress bar, plus Hint, Undo and Reset.
- **Workbench Catalog** picks which robot kit to unpack onto the table.
- Part names pop up above the crosshair when you look at a part.

### Guide Book

An educational book that follows the robot being built.

- A contents page, an overview page, one page per step, and a final Test & Learn page.
- Every step page shows a rendered picture of the part, what the part is, how to attach it, why it matters, which joint it moves, and which parts must be placed first.
- Each step shows whether it is placed, next, or locked, based on the player's progress. **Go to My Step** jumps to the current step.
- Students can open the book from the catalog with **Read Guide** before they start building.
- Learning topics include servo motors, kinematic chains, degrees of freedom, torque and workspace for the arm, and sense–decide–act, infrared sensors, differential drive, PWM and PID control for the line follower.

### Testing the robots

- **Joint Test Bench:** move the finished arm's Shoulder Pan, Shoulder Lift, Elbow Flex, Wrist Flex, Wrist Roll and Gripper within their real joint limits. **Zero Pose** resets every joint.
- **Track Editor:** paint a line follower track from Straight, Curve, Corner and Blank tiles.
- **Line Follower Run:** the robot reads the track with five sensors and steers with a PID controller. A slider changes its speed. If it loses the line, pick it up and put it back at the start.

### Game shell

- Title screen with an orbiting camera, plus **Play Workshop**, **Settings**, **About** and **Quit**.
- First-person movement with sprint, jump, crouch and zoom.
- Pause menu: Resume, Settings, Restart Assembly, Return to Title, Quit.
- Settings: mouse sensitivity, invert look, music and SFX volume, HD graphics, fullscreen, Guided Blueprint Ghost, and Snap Orientation Assist. Settings are saved automatically.
- **About** page: the problem, our solution, and the team.

## Controls

| Action | Input |
| --- | --- |
| Walk / sprint | `W` `A` `S` `D` / hold `Left Shift` |
| Look around | Mouse |
| Jump / crouch | `Space` / `C` |
| Zoom | Mouse wheel or hold right mouse button |
| Pick up and place a part | Hold and release left mouse button |
| Rotate held part | `Q` / `E` |
| Hint | `H` |
| Workbench Catalog | `F` near the assembly table |
| Blueprint Drawer | `B` or `Tab` |
| Undo last part | `Ctrl` + `Z` |
| Guide Book | `G` (turn pages with `←` / `→`) |
| Free the cursor (Joint Test Bench) | `Tab` |
| Track Editor / Line Follower Run | `F` at the flag icon |
| Track Editor: place / rotate / paint | Left click / right click / hold and drag |
| Pause, or close a menu | `Esc` |
| Fullscreen | `F11` |

## Getting started

### Play without installing

Open the web build on itch.io: **<https://farelhasudungan.itch.io/robot-assembly-simulator>**

### Run from source

**Requirements**

- [Unity Hub](https://unity.com/download) with Unity **6000.3.28f1**
- [Git LFS](https://git-lfs.com/): models, textures and part pictures are stored in LFS

**Steps**

1. Clone the repository with LFS files:

   ```bash
   git lfs install
   git clone https://github.com/farelhasudungan/robot-assembly-simulator.git
   ```

2. In Unity Hub, choose **Add → Add project from disk** and select the cloned folder. The first import takes a few minutes.
3. Open `Assets/Scenes/RobotTest.unity`.
4. Press **Play**.

If models appear as small text files or pink materials, the LFS files were not downloaded. Run `git lfs pull` in the repository folder.

## Building

Open **File → Build Profiles**, make sure `Assets/Scenes/RobotTest.unity` is in the scene list, then build for one of these targets:

- **Windows:** the standard Windows build.
- **Web (WebGL):** the project includes a custom template, `Assets/WebGLTemplates/RobotWorkshopHD`, with HD rendering and fullscreen support. Select it under **Player Settings → Resolution and Presentation → WebGL Template**.

## Project structure

```
Assets/
├── Editor/            Editor tools that build robots, the workshop, the track and the guide pictures
├── Robot/
│   ├── SO101/         SO-101 arm: meshes, prefabs, assembly steps, guide book, source STL/URDF
│   │   └── Scripts/   Assembly system, input, UI, first-person controller, guide book view
│   └── Gruzik/        Line follower: models, prefabs, assembly steps, guide book
├── Tiles/             Line follower track tiles, track editor and run mode scripts
├── Workshop/          Basement environment: models, materials, textures, game state and settings
├── UI/                UI Toolkit layout (WorkshopUI.uxml) and theme (WorkshopTheme.uss)
├── WebGLTemplates/    RobotWorkshopHD web template
└── Scenes/            RobotTest.unity (main scene)
Tools/                 Python scripts to convert the line follower STEP model and extract track tiles
```

## Editor tools

The content is generated by Editor scripts, so it can be rebuilt after a change. They are in the Unity menu under **Tools**:

| Menu | What it does |
| --- | --- |
| `Tools/SO101/Convert STL` | Converts the SO-101 STL files into Unity meshes |
| `Tools/SO101/Build All` · `Verify Build` | Builds the SO-101 part prefabs and assembled arm from the URDF, then checks them |
| `Tools/SO101/Generate Assembly Steps` | Writes the SO-101 build order and part dependencies from the assembled prefab |
| `Tools/SO101/Build Assembly Table` | Adds any missing scene objects: assembly table, parts bin, station, player, room and UI |
| `Tools/SO101/Run Assembly Tests` | Runs the assembly rules without the mouse and reports pass or fail |
| `Tools/Gruzik/Add To Game` | Adds the line follower to the catalog and the parts bench |
| `Tools/Line Track/Build` | Sets up the track area, tile materials, flag, track editor and run mode |
| `Tools/Guide Book/Generate Part Images` | Renders a picture of every part and finished robot for the guide book |

The Python scripts in `Tools/` prepare source assets outside Unity. Usage notes are at the top of each script.

## Computer graphics concepts

| Concept | Where it is used |
| --- | --- |
| Geometric transformations | Picking, rotating and snapping parts; moving the line follower on the track |
| Hierarchical transformations | The arm's kinematic chain in the Joint Test Bench (forward kinematics) |
| Viewing and projection | First-person perspective camera, zoom by field of view, orbiting title camera |
| Lighting and shading | URP lighting, normal-mapped wood and plaster, emissive lamps, windows and screens |
| Transparency | Guided Blueprint Ghost silhouette (alpha blending) |
| Texture mapping | Track tiles, workshop textures, box-projected UVs on the converted robot meshes |
| Raycasting | Selecting parts and showing part names under the crosshair |
| Offscreen rendering | Guide book part pictures rendered to a texture with an auto-framed camera |
| Image processing | Track tiles thresholded into binary masks for the line follower's sensors |

## Team

**Class E, Group 2**, lectured by Wijayanti Nurul Khotimah, S.Kom., M.Sc., Ph.D.

| Name | Student ID | GitHub | Main contributions |
| --- | --- | --- | --- |
| Farrel Hasudungan Immanuel Limbong | 5025241016 | [@farelhasudungan](https://github.com/farelhasudungan) | SO-101 arm model and assembly, workshop environment, title screen and menus, settings, first-person controller, WebGL build |
| Riyan Fadli Amazzadin | 5025241068 | [@shikajiko](https://github.com/shikajiko) | Line follower model and assembly, track tiles, track editor, line follower run mode |
| Raditya Zhafran Pranuja | 5025241120 | [@rdtzaa](https://github.com/rdtzaa) | Guide Book for both robots, rendered part pictures, About page |

## Credits and licenses

| Asset | Source | License |
| --- | --- | --- |
| SO-101 robot arm | [TheRobotStudio/SO-ARM100](https://github.com/TheRobotStudio/SO-ARM100) | Apache 2.0 |
| Line follower (GRUZIK 2.0 light) | [NYDEREK/LineFollower_GRUZIK2.0-light](https://github.com/NYDEREK/LineFollower_GRUZIK2.0-light) | MIT |
| Line follower track tiles | [robotsquare.com](https://robotsquare.com/2012/11/28/line-following/index.html) | Free to use and print, as stated by the author |
| Workshop props and environment | Made by the team in Blender | Original work |

Details of how the SO-101 files were converted are in [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md).
