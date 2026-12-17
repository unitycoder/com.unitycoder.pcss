# UnityCoder PCSS Shadows

Percentage-Closer Soft Shadows (PCSS) for Unity URP. Shadows are sharper close to the object casting them and become softer farther away.

Works with existing URP Lit materials and uses the main directional light's shadow map. No new materials or renderer features are required.

## Installation

1. In Unity, open **Window > Package Manager**.
2. Open the **+** / Install menu and select **Install package from git URL**.
3. Enter the following URL and click Install.

```text
https://github.com/unitycoder/com.unitycoder.pcss.git
```

Alternatively, install a release's `.tgz` file using **Install package from tarball**, or extract the source package and use **Install package from disk** with its `package.json`.

Installing the package adds the PCSS tools and runtime component. The URP shader is only modified when you run the installer in the next section.


<img width="1958" height="710" alt="image" src="https://github.com/user-attachments/assets/c66c5130-5aba-4b76-abf7-cd80d3c470ec" />

## Features

- Contact-hardening directional shadows.
- Adjustable light angular diameter, blocker search, and filtering.
- Shadow cascade blending with a configurable transition width.
- Debug views for filter radius and cascade boundaries.
- Editor installer with compatibility checks, backups, and restoration.
- Runtime control through a single scene component.

## Requirements

- Unity 6.7 (6000.7.x).
- Universal Render Pipeline (URP) 17.7.x.
- Windows PC with Direct3D 11 or Direct3D 12.
- Git installed when installing through the Git URL.

The plugin is experimental. Unity Editor import, full shader compilation, and rendering have yet to be verified in Unity. Test in a copy of your project or a clean version-control branch first.

## Setup

### 1. Install the URP shader modification

1. Exit Play Mode and save your scenes.
2. Open **Tools > UnityCoder > PCSS > 1 - Check compatibility**. Check the Console for the detected URP version, package source, and compatibility result.
3. Open **Tools > UnityCoder > PCSS > 2 - Install** and confirm the modification.
4. Wait for Unity to finish importing or resolving packages, then restart Unity.

### 2. Configure URP and the directional light

Select the active URP asset in your Project window. Check both the Graphics and Quality settings if you use different URP assets for different quality levels.

- Enable the main directional light and its real-time shadows.
- Set the directional light's **Shadow Type** to **Soft Shadows**.
- Set the main light's shadow resolution to 2048 or 4096 for initial testing.
- Under **Shadows**, configure the shadow distance and cascade count. Start with one cascade for the first test, then try two or four.
- Ensure your objects cast and receive shadows.
- If the renderer has a Screen Space Shadows Renderer Feature, disable it for the initial test. Standard URP shadow sampling is the reference setup for this plugin.

### 3. Add the PCSS controller

1. Open **Tools > UnityCoder > PCSS > Add scene controller**.
2. Select the new **PCSS Shadows** GameObject in the Hierarchy.
3. Adjust the **UnityCoder PCSS** component in the Inspector.
4. Save the scene.

Use one active controller per loaded set of scenes. It applies the settings to all cameras and works in Edit Mode and Play Mode. Disabling the component restores the default URP shadow filtering at runtime.

## Recommended starting settings

| Setting | Default | Description |
| --- | ---: | --- |
| Angular Diameter | 1.5 | Light angular diameter in degrees. Larger values produce wider penumbras. Try 0.53 for a sun-sized light. |
| Max Radius Texels | 8 | Limits the blocker search and filter radius in shadow-map texels. |
| Extra Bias Texels | 0.1 | Additional receiver bias. Increase carefully if there is self-shadowing. |
| Search Distance | 10 | Estimated maximum blocker separation in world units used to size the search. |
| Blocker Samples | 12 | Samples used to estimate blocker depth. |
| Filter Samples | 24 | Samples used to filter the shadow. |
| Cascade Blend | 0.2 | Fraction of each cascade sphere used for blending into a later cascade. |
| Visualize Radius | Off | Debug view showing the estimated filter radius. |
| Visualize Cascades | Off | Debug view showing cascade regions with different grayscale attenuation. |

For better performance, try reducing Blocker Samples to 8 and Filter Samples to 12. Increase the samples if the shadows show visible sampling patterns or thin casters are missed. Tune the directional light's standard URP shadow bias before adjusting Extra Bias Texels.

## What changes in URP?

PCSS needs access to the main directional light's shadow map and replaces its filtering function at the shader level. The installer modifies one URP shader library file:

```text
Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl
```

The installer handles URP sources in two ways:

| Existing URP source | Installer behavior |
| --- | --- |
| Already embedded at `Packages/com.unity.render-pipelines.universal` | Backs up and patches the existing `Shadows.hlsl` in place. Other files are retained. |
| Built-in, registry, Git, external local package, or tarball | Copies the resolved URP package into the project at `Packages/com.unity.render-pipelines.universal` and patches the copy. |

The original package cache, external URP source, and URP manifest dependency are left intact. The embedded package takes precedence over the original URP package source.

The shader modification affects the main directional light's atlas-based shadow sampling. The existing URP sampling function remains available when the controller is disabled. Other lights continue to use normal URP shadows.

### Backup files

The installer stores the original shader, a snapshot of the patched shader, and the installation mode in this hidden directory:

```text
Packages/com.unity.render-pipelines.universal/.unitycoder-pcss/
    Shadows.original.hlsl
    Shadows.patched.hlsl
    mode.txt
```

Keep these files. They are required to safely restore or upgrade the shader. If you share the project through version control, include the embedded URP package, the hidden backup directory, and your PCSS package dependency.

An embedded URP package does not automatically pick up changes from newer URP versions. Restore the original URP before upgrading Unity or URP, and reapply the PCSS modification afterward if the new version is supported.

## Testing

Create a plane and two cubes with URP Lit materials. Place one cube directly on the plane and lift the other three metres. Use an angled directional light and temporarily increase Angular Diameter to 4.

The lifted cube should cast a shadow with a wider penumbra. Disable the PCSS controller to compare with the original URP filtering. Repeat the test with multiple shadow cascades and move the camera around.

### Troubleshooting

**Circular hard-shadow regions when moving the camera**

- Temporarily set Cascade Count to 1. If the circle disappears, a cascade transition is likely involved.
- Enable Visualize Cascades to locate cascade boundaries. Disable the debug view afterward.
- Set Cascade Blend to 0.2. Try 0.3 if a seam remains.
- Compare with PCSS disabled.

Blending requires both cascades to cover the receiver. It evaluates a second PCSS sample in the transition region, which increases GPU cost there.

**PCSS has no visible effect**

- Check that the installer reports the shader as patched.
- Check that the PCSS controller is active.
- Verify the active URP asset, directional light, shadow settings, and graphics API.
- Temporarily increase Angular Diameter and Shadow Resolution.
- Disable Screen Space Shadows for the initial test.

**The compatibility check fails**

Check the Console for the exact URP version, source, resolved path, and reason. The installer refuses an unexpected shader layout to avoid patching incompatible source code. If Unity resolves URP from a different location while an embedded copy exists, inspect the package configuration before retrying.

## Updating PCSS

For v0.1.2 or newer installer-managed patches:

1. Update the PCSS package in Package Manager, or replace its local package files.
2. Run **1 - Check compatibility** and **2 - Install** again.
3. Restart Unity.

If a newer shader revision is available, the installer upgrades the existing patch using the original backup. The scene controller settings are retained. If the shader has been edited since installation, merge those edits before upgrading.

For v0.1.1 and earlier installations without a backup record, restore the original URP first. If migrating from the standalone script, record your settings, restore URP using the old installer, and remove the old script and component before installing the UPM package.

## Uninstalling or restoring URP

1. Disable the PCSS controller and exit Play Mode.
2. Run **Tools > UnityCoder > PCSS > 3 - Restore original URP**.
3. Confirm, wait for Unity to finish resolving packages, and restart Unity.
4. Remove the PCSS Shadows GameObject and uninstall UnityCoder PCSS Shadows in Package Manager if you no longer need it.

The restore command handles each installation mode differently:

- **Previously embedded URP:** Restores only the backed-up `Shadows.hlsl` and retains unrelated URP files. If the shader was edited after installation, restore stops so those changes can be merged.
- **PCSS-created embedded copy:** Moves the entire embedded URP package to a uniquely named `PCSS-Backup-...` directory at the project root. Unity then resolves the original URP package source.
- **Legacy patch:** Confirm restoration only if the previous installer created the embedded URP copy.

The backups are preserved outside `Packages`.

Uninstalling PCSS through Package Manager alone does not remove its URP shader modification. Run Restore original URP first.

If the restore menu cannot be accessed, close Unity. For a previously embedded package, compare the current shader with the patched backup and restore the original shader while preserving any later edits. Move the hidden backup directory outside the package. For a PCSS-created embedded copy, move only that copy out of `Packages`, then reopen Unity.

## Current limitations

- Main directional light only. Spot and point light shadows retain URP filtering.
- Windows Direct3D 11 and 12 only. Other graphics APIs use the original URP sampling function.
- Custom shaders that bypass the patched URP sampling function are unaffected.
- Cascade blending assumes standard URP directional shadow atlas layout and orthographic shadow projections.
- Thin casters, grazing angles, and cascade transitions may show artifacts.
- Fixed sampling pattern without temporal accumulation.

Installer filesystem tests and standalone DirectX shader compilation tests have passed. Full Unity integration, actual D3D11 shader bytecode, forward/deferred rendering, and GPU performance still need validation in Unity.
