# Third party notices

## SO-ARM100 / SO-101 arm

The robot geometry used by this project comes from the SO-ARM100 repository by TheRobotStudio,
released under the Apache License, Version 2.0.

    Project: https://github.com/TheRobotStudio/SO-ARM100
    Author:  TheRobotStudio
    License: Apache License 2.0
    Files used: STL/SO101/Individual/*.stl (part geometry)
                Simulation/SO100/assets/Rotation_Pitch_Motor.stl (STS3215 servo body)
                Simulation/SO101/so101_new_calib.urdf (joint origins, axes, limits)

Changes made for this project: the STL part files were copied into
Assets/Robot/SO101/SourceSTL, converted to Unity mesh assets (vertex welding, angle thresholded
smooth normals, box projected UVs, millimeters to meters), one SO100 servo mesh was rotated into the
SO101 servo frame and shared by all six servos, and the parts were renamed to PascalCase part IDs. The URDF was copied to Assets/Robot/SO101/SourceURDF and is read at build time for joint
origins, axes and limits. No geometry was modified beyond that conversion.