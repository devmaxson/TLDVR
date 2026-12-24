# Third-party components

TLDVR uses the locally installed game and local generated IL2CPP reference assemblies. These game files and reference assemblies are excluded from the distribution. A supported copy of the game with WINTERMUTE (including Episode 5) and TALES FROM THE FAR TERRITORY is required.

## Installed directly from official upstream sources

Setup verifies the exact length and SHA-256 of every archive against [installer/dependency-downloads.json](installer/dependency-downloads.json). MelonLoader 0.7.3 x64 is supplied by its [official release](https://github.com/LavaGang/MelonLoader/releases/tag/v0.7.3) under Apache-2.0 with dependency-specific terms. The two Windows native OpenXR libraries match the official com.unity.xr.openxr 1.16.1 package and are fetched directly from that package. Python 3.10.11, Blender 5.1.1 and the pinned Python wheels are obtained from their official sources for local resource generation. Their license notices accompany those upstream archives. Python 3.10.11 is used only in an isolated offline generator environment because the verified generator uses that exact interpreter.

## Unity-dependent runtime components

The integrated mod includes six managed assemblies compiled using the Unity package sources in the TLDVR Runtime Unity project. Unity Input System 1.18.0, XR Management 4.5.4, XR Core Utilities 2.5.3, OpenXR 1.16.1 and Legacy Input Helpers 2.1.13 are governed by the package notices reproduced below and the [Unity Companion License](https://unity.com/legal/licenses/unity-companion-license) or [Unity Package Distribution License](https://unity.com/legal/licenses/unity-package-distribution-license) as applicable. These licenses are specific to Unity-dependent project content. They also retain the separate OpenXR and other applicable third-party license terms.

The Long Dark and its game content are the property of their respective rights holders. TLDVR is an independent fan project by devmaxson and is free of charge.

## Exact Unity package copyright and notice texts

### com.unity.inputsystem-LICENSE.md

com.unity.inputsystem copyright © 2024 Unity Technologies

Licensed under the Unity Companion License for Unity-dependent projects (see [https://unity3d.com/legal/licenses/unity_companion_license](https://unity3d.com/legal/licenses/unity_companion_license)).

Unless expressly provided otherwise, the Software under this license is made available strictly on an “AS IS” BASIS WITHOUT WARRANTY OF ANY KIND, EXPRESS OR IMPLIED. Please review the license for details on these and other terms and conditions.

### com.unity.xr.core-utils-LICENSE.md

XR Core Utilities copyright © 2021 Unity Technologies

Licensed under the Unity Companion License for Unity-dependent projects--see [Unity Companion License](http://www.unity3d.com/legal/licenses/Unity_Companion_License).

Unless expressly provided otherwise, the Software under this license is made available strictly on an “AS IS” BASIS WITHOUT WARRANTY OF ANY KIND, EXPRESS OR IMPLIED. Please review the license for details on these and other terms and conditions.

### com.unity.xr.legacyinputhelpers-LICENSE.md

com.unity.xr.legacyinputhelpers copyright © 2025 Unity Technologies

Licensed under the Unity Companion License for Unity-dependent projects--see [Unity Companion License](http://www.unity3d.com/legal/licenses/Unity_Companion_License).

Unless expressly provided otherwise, the Software under this license is made available strictly on an “AS IS” BASIS WITHOUT WARRANTY OF ANY KIND, EXPRESS OR IMPLIED. Please review the license for details on these and other terms and conditions.

### com.unity.xr.legacyinputhelpers-Third Party Notices.md

This package contains third-party software components governed by the license(s) indicated below:
---------
Component Name: ArmModel.cs, SwingArmModel.cs, TransitionArmModel.cs

License Type: "Apache 2.0"

// Copyright 2016 Google Inc. All rights reserved.
//
// Licensed under the Apache License, Version 2.0 (the "License");
// you may not use this file except in compliance with the License.
// You may obtain a copy of the License at
//
//     http://www.apache.org/licenses/LICENSE-2.0
//
// Unless required by applicable law or agreed to in writing, software
// distributed under the License is distributed on an "AS IS" BASIS,
// WITHOUT WARRANTIES OR CONDITIONS OF ANY KIND, either express or implied.
// See the License for the specific language governing permissions and
// limitations under the License.

### com.unity.xr.management-LICENSE.md

com.unity.xr.management copyright © 2025 Unity Technologies ApS

Licensed under the Unity Companion License for Unity-dependent projects--see [Unity Companion License](http://www.unity3d.com/legal/licenses/Unity_Companion_License).

Unless expressly provided otherwise, the Software under this license is made available strictly on an “AS IS” BASIS WITHOUT WARRANTY OF ANY KIND, EXPRESS OR IMPLIED. Please review the license for details on these and other terms and conditions.

### com.unity.xr.openxr-LICENSE.md

com.unity.xr.openxr copyright © 2025 Unity Technologies ApS

Source code of the package is licensed under the Unity Companion License (see https://unity3d.com/legal/licenses/unity_companion_license); otherwise licensed under the Unity Package Distribution License (see https://unity3d.com/legal/licenses/Unity_Package_Distribution_License ).

Unless expressly provided otherwise, the software under this license is made available strictly on an “AS IS” BASIS WITHOUT WARRANTY OF ANY KIND, EXPRESS OR IMPLIED. Please review the license for details on these and other terms and conditions.

### com.unity.xr.openxr-Third Party Notices.md

This package contains third-party software components governed by the license(s) indicated below:
---------

Component Name: OpenXR-SDK-Source (https://github.com/KhronosGroup/OpenXR-SDK-Source)

License Type: Apache 2.0

   Licensed under the Apache License, Version 2.0 (the "License");
   you may not use this file except in compliance with the License.
   You may obtain a copy of the License at

       http://www.apache.org/licenses/LICENSE-2.0

   Unless required by applicable law or agreed to in writing, software
   distributed under the License is distributed on an "AS IS" BASIS,
   WITHOUT WARRANTIES OR CONDITIONS OF ANY KIND, either express or implied.
   See the License for the specific language governing permissions and
   limitations under the License.

---------

Component Name: Oculus OpenXR Mobile SDK

License Type: Oculus SDK License Agreement

   Copyright © Facebook Technologies, LLC and its affiliates. All rights reserved.

   The text of this may be found at: https://developer.oculus.com/licenses/oculussdk/

Detail: Applicable when "Oculus Quest Support" feature is enabled with Android build target.

