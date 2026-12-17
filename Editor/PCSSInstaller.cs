using System;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEngine;

namespace UnityCoder.Shadows
{
    internal static class PCSSInstaller
    {
        [MenuItem("Tools/UnityCoder/PCSS/Add scene controller")]
        static void AddController()
        {
            var existing = UnityEngine.Object.FindFirstObjectByType<UnityCoderPCSS>(FindObjectsInactive.Include);
            if (existing != null)
            {
                Selection.activeGameObject = existing.gameObject;
                return;
            }
            var go = new GameObject("PCSS Shadows");
            Undo.RegisterCreatedObjectUndo(go, "Create PCSS controller");
            Undo.AddComponent<UnityCoderPCSS>(go);
            Selection.activeGameObject = go;
        }

        const string Package = "com.unity.render-pipelines.universal";
        const string Relative = "ShaderLibrary/Shadows.hlsl";
        const string Marker = "// UnityCoder PCSS 0.1";
        const string Revision = "// UnityCoder PCSS shader revision 3";
        static string Root => Directory.GetParent(Application.dataPath).FullName;
        static string Destination => Path.Combine(Root, "Packages", Package);

        const string StateFolder = ".unitycoder-pcss";
        const string OriginalFile = "Shadows.original.hlsl";
        const string PatchedFile = "Shadows.patched.hlsl";
        const string ModeFile = "mode.txt";
        static string StatePath(string packagePath) => Path.Combine(packagePath, StateFolder);
        static string BackupPath => Path.Combine(Root, "PCSS-Backup-" + Guid.NewGuid().ToString("N"));

        [MenuItem("Tools/UnityCoder/PCSS/1 - Check compatibility")]
        static void Check() => Prepare(false);

        [MenuItem("Tools/UnityCoder/PCSS/2 - Install")]
        static void Install() => Prepare(true);

        static bool SamePath(string first, string second)
        {
            var comparison = Application.platform == RuntimePlatform.WindowsEditor
                ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
            return string.Equals(Path.GetFullPath(first).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar),
                Path.GetFullPath(second).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar), comparison);
        }

        static void EnsureNotPlaying()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
                throw new InvalidOperationException("Exit Play Mode first.");
        }

        static void RejectLink(string path)
        {
            if ((File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0)
                throw new IOException("PCSS will not modify or traverse a linked file or directory: " + path);
        }

        static UnityEditor.PackageManager.PackageInfo GetInstalledURP()
        {
            var info = UnityEditor.PackageManager.PackageInfo.FindForAssetPath(
                "Packages/" + Package + "/" + Relative);
            if (info == null || string.IsNullOrEmpty(info.resolvedPath))
                throw new InvalidOperationException("URP has not resolved. Wait for Package Manager and try again.");
            return info;
        }

        static void Prepare(bool install)
        {
            EnsureNotPlaying();
            if (!Application.unityVersion.StartsWith("6000.7.", StringComparison.Ordinal))
                throw new InvalidOperationException("This installer targets Unity 6000.7 only.");

            var info = GetInstalledURP();
            Debug.Log("PCSS detected URP " + info.version + " (" + info.source + ") at " + info.resolvedPath);
            if (!info.version.StartsWith("17.7.", StringComparison.Ordinal))
                throw new InvalidOperationException("Expected URP 17.7.x, found " + info.version + ".");

            bool existing = SamePath(info.resolvedPath, Destination);
            if (Directory.Exists(Destination) && !existing)
                throw new InvalidOperationException("A URP directory already exists at " + Destination +
                    ", but Unity resolved a different package at " + info.resolvedPath +
                    ". Restart Unity or resolve the package conflict first. No files changed.");

            string file = Path.Combine(info.resolvedPath, Relative);
            string source = File.ReadAllText(file);
            // Only project-local canonical URP can be edited directly.
            // Registry, built-in, Git and local external packages are copied.
            if (existing)
            {
                RejectLink(Path.Combine(Root, "Packages"));
                RejectLink(Destination);
                RejectLink(Path.GetDirectoryName(file));
                RejectLink(file);
            }
            if (source.Contains(Marker))
            {
                if (source.Contains(Revision))
                {
                    Debug.Log("PCSS shader revision 3 is already installed. No files changed.");
                    return;
                }
                if (!existing)
                    throw new InvalidOperationException("The older PCSS patch is in an external package. Restore its original shader there before installing.");
                UpgradePatch(file, source, install);
                return;
            }

            if (Directory.Exists(StatePath(info.resolvedPath)))
                throw new InvalidOperationException("A previous PCSS backup exists without a shader patch at " +
                    StatePath(info.resolvedPath) + ". Preserve that backup outside the package before retrying.");

            string patched = PatchSource(source);
            Debug.Log("PCSS source check passed. " + (existing ?
                "Existing embedded URP will be patched in place." :
                "URP will be copied into Packages before patching.") + " GPU compilation still required.");
            if (!install) return;

            string action = existing
                ? "Patch the shadow shader in your existing URP package? The original shader will be backed up. Other URP files will be preserved."
                : "Copy URP " + info.version + " (" + info.source + ") into Packages and patch the copy? " +
                  "The original package and manifest remain unchanged. The embedded copy overrides the original until restored.";
            if (!EditorUtility.DisplayDialog("Install UnityCoder PCSS",
                action + "\n\nSave your scenes and restart Unity after installation.", "Install", "Cancel"))
                return;

            if (existing)
            {
                ApplyPatch(Destination, source, patched, "existing");
                AssetDatabase.Refresh();
            }
            else
            {
                RejectLink(Path.Combine(Root, "Packages"));
                string stage = Path.Combine(Root, "Library", "PCSS-" + Guid.NewGuid().ToString("N"));
                try
                {
                    CopyTree(info.resolvedPath, stage);
                    ApplyPatch(stage, source, patched, "copied");
                    Directory.Move(stage, Destination);
                }
                finally
                {
                    if (Directory.Exists(stage)) Directory.Delete(stage, true);
                }
                UnityEditor.PackageManager.Client.Resolve();
            }
            Debug.Log("PCSS installed. Restart Unity, then add UnityCoder PCSS to one active object.");
        }

        static void UpgradePatch(string file, string source, bool install)
        {
            string state = StatePath(Destination);
            string original = Path.Combine(state, OriginalFile);
            string previous = Path.Combine(state, PatchedFile);
            string modeFile = Path.Combine(state, ModeFile);
            if (!File.Exists(original) || !File.Exists(previous) || !File.Exists(modeFile))
                throw new InvalidOperationException("This legacy PCSS patch has no complete backup. Run Restore original URP before installing the new revision.");
            RejectLink(state);
            RejectLink(original);
            RejectLink(previous);
            RejectLink(modeFile);
            string mode = File.ReadAllText(modeFile).Trim();
            if ((mode != "existing" && mode != "copied") || File.ReadAllText(previous) != source)
                throw new InvalidOperationException("The existing PCSS shader or backup was modified. Compare it with the original and patched files at " +
                    state + ". No files changed.");
            string pristine = File.ReadAllText(original);
            if (pristine.Contains(Marker))
                throw new InvalidOperationException("The original PCSS backup already contains a patch. No files changed.");
            string updated = PatchSource(pristine);
            Debug.Log("PCSS shader upgrade is compatible. The original backup will be retained.");
            if (!install || !EditorUtility.DisplayDialog("Upgrade UnityCoder PCSS",
                "Update the embedded PCSS shader to add cascade blending? The original backup and scene settings are preserved.",
                "Upgrade", "Cancel")) return;
            if (File.ReadAllText(file) != source || File.ReadAllText(previous) != source)
                throw new InvalidOperationException("The PCSS shader changed while preparing the upgrade. No files changed.");
            string staged = Path.Combine(state, Guid.NewGuid().ToString("N") + ".tmp");
            try
            {
                File.WriteAllText(staged, updated, new UTF8Encoding(false));
                ReplaceFrom(staged, file);
                try
                {
                    ReplaceFrom(staged, previous);
                }
                catch
                {
                    ReplaceFrom(previous, file);
                    throw;
                }
            }
            finally
            {
                if (File.Exists(staged)) File.Delete(staged);
            }
            AssetDatabase.Refresh();
            Debug.Log("PCSS shader upgraded. Restart Unity and set Cascade Blend to 0.2.");
        }

        static string PatchSource(string source)
        {
            var hook = new Regex(
                @"\bresult\s*=\s*SampleShadowmap\s*\(\s*TEXTURE2D_ARGS\s*\(\s*" +
                @"_MainLightShadowmapTexture\s*,\s*sampler_LinearClampCompare\s*\)\s*," +
                @"\s*shadowCoord\s*,\s*shadowSamplingData\s*,\s*shadowParams\s*,\s*false\s*\)\s*;");
            var start = Regex.Matches(source,
                @"(?m)^[ \t]*(?:inline\s+)?(?:half|real|float)\s+SampleMainLightRealtimeShadow\s*\(");
            if (hook.Matches(source).Count != 1 || start.Count == 0 ||
                start[0].Index > hook.Match(source).Index ||
                !source.Contains("_MainLightWorldToShadow") ||
                !source.Contains("_CascadeShadowSplitSphereRadii") ||
                !source.Contains("_CascadeShadowSplitSpheres0") ||
                !source.Contains("_CascadeShadowSplitSpheres1") ||
                !source.Contains("_CascadeShadowSplitSpheres2") ||
                !source.Contains("_CascadeShadowSplitSpheres3"))
                throw new InvalidOperationException("Unexpected Shadows.hlsl layout. No files changed.");
            string patched = hook.Replace(source, match => @"
            {
                #if defined(SHADER_API_D3D11) || defined(SHADER_API_D3D12)
                [branch] if (_UCPCSSConfig.x > 0.0)
                    result = UCPcssEvaluate(shadowCoord.xyz, shadowParams.x);
                else
                #endif
                {
                    " + match.Value + @"
                }
            }
");
            patched = patched.Insert(start[0].Index, ShaderCode);
            return patched;
        }

        static void ApplyPatch(string packagePath, string source, string patched, string mode)
        {
            string file = Path.Combine(packagePath, Relative);
            string state = StatePath(packagePath);
            if (Directory.Exists(state) || File.ReadAllText(file) != source)
                throw new InvalidOperationException("URP changed during installation. No files changed.");
            Directory.CreateDirectory(state);
            try
            {
                File.Copy(file, Path.Combine(state, OriginalFile));
                File.WriteAllText(Path.Combine(state, PatchedFile), patched, new UTF8Encoding(false));
                File.WriteAllText(Path.Combine(state, ModeFile), mode);
                ReplaceFrom(Path.Combine(state, PatchedFile), file);
            }
            catch
            {
                // Keep the original backup if the write succeeded before a later error.
                if (File.Exists(file) && File.ReadAllText(file) == source)
                    Directory.Delete(state, true);
                throw;
            }
        }

        static void ReplaceFrom(string from, string to)
        {
            // Atomic replacement on the same filesystem. The temporary file lives
            // in the hidden backup folder, so Unity does not import it.
            string temp = Path.Combine(Path.GetDirectoryName(from), Guid.NewGuid().ToString("N") + ".tmp");
            try
            {
                File.Copy(from, temp);
                File.SetAttributes(temp, FileAttributes.Normal);
                File.Replace(temp, to, null);
            }
            finally
            {
                if (File.Exists(temp)) File.Delete(temp);
            }
        }

        static void CopyTree(string from, string to)
        {
            Directory.CreateDirectory(to);
            foreach (string file in Directory.GetFiles(from))
            {
                if (Path.GetFileName(file) == ".git") continue;
                RejectLink(file);
                string dest = Path.Combine(to, Path.GetFileName(file));
                File.Copy(file, dest);
                File.SetAttributes(dest, FileAttributes.Normal);
            }
            foreach (string dir in Directory.GetDirectories(from))
            {
                if (Path.GetFileName(dir) == ".git") continue;
                RejectLink(dir);
                CopyTree(dir, Path.Combine(to, Path.GetFileName(dir)));
            }
        }

        [MenuItem("Tools/UnityCoder/PCSS/3 - Restore original URP")]
        static void Restore()
        {
            EnsureNotPlaying();
            var info = GetInstalledURP();
            string file = Path.Combine(Destination, Relative);
            if (!SamePath(info.resolvedPath, Destination) || !File.Exists(file))
                throw new InvalidOperationException("The resolved URP is not a project-local embedded package. No files changed.");
            RejectLink(Path.Combine(Root, "Packages"));
            RejectLink(Destination);
            RejectLink(Path.GetDirectoryName(file));
            RejectLink(file);
            string state = StatePath(Destination);
            string source = File.ReadAllText(file);
            if (!source.Contains(Marker))
            {
                Debug.Log("PCSS is not patched in the resolved URP package.");
                return;
            }

            string mode = "legacy";
            if (Directory.Exists(state))
            {
                RejectLink(state);
                string modeFile = Path.Combine(state, ModeFile);
                string originalFile = Path.Combine(state, OriginalFile);
                string patchedFile = Path.Combine(state, PatchedFile);
                if (!File.Exists(modeFile) || !File.Exists(originalFile) || !File.Exists(patchedFile))
                    throw new InvalidOperationException("Incomplete PCSS backup at " + state + ". No files changed.");
                RejectLink(modeFile);
                RejectLink(originalFile);
                RejectLink(patchedFile);
                mode = File.ReadAllText(modeFile).Trim();
                if (mode != "existing" && mode != "copied")
                    throw new InvalidOperationException("Unknown PCSS backup mode. No files changed.");
                if (mode == "existing" && source != File.ReadAllText(patchedFile))
                    throw new InvalidOperationException("Shadows.hlsl was edited after PCSS installation. " +
                        "Merge your changes using the original and patched copies at " + state +
                        " before restoring. No files changed.");
            }

            string backup = BackupPath;
            string message = mode == "existing"
                ? "Restore only the original Shadows.hlsl in your existing embedded URP? The prior shader copies will be preserved at " + backup + "."
                : mode == "legacy"
                    ? "This patch has no installation record (v0.1.1 or earlier). If the old installer created this embedded URP, move it to " + backup + " and restore the original package source? The full directory will be preserved."
                    : "Move the PCSS-created embedded copy to " + backup + " and restore the original package source?";
            if (!EditorUtility.DisplayDialog("Restore original URP", message, "Restore", "Cancel"))
                return;

            if (mode == "existing")
            {
                ReplaceFrom(Path.Combine(state, OriginalFile), file);
                Directory.Move(state, backup);
                AssetDatabase.Refresh();
            }
            else
            {
                Directory.Move(Destination, backup);
                UnityEditor.PackageManager.Client.Resolve();
            }
            Debug.Log("PCSS restored. Backup preserved at " + backup + ". Restart Unity.");
        }

        const string ShaderCode = @"
// UnityCoder PCSS 0.1
// UnityCoder PCSS shader revision 3
#if defined(SHADER_API_D3D11) || defined(SHADER_API_D3D12)
float4 _UCPCSSConfig;
float4 _UCPCSSQuality;
float4 _UCPCSSCascade; // x: transition fraction, y: visualize cascade index

float2 UCPcssDisk(int i, int count)
{
    float s, c;
    sincos(2.39996323 * i, s, c);
    return float2(c, s) * sqrt((float)i / (float)count);
}

bool UCPcssValidCoord(float3 sc, int index, float2 size, int tile)
{
    if (sc.z <= 0.0 || sc.z >= 1.0) return false;
    int2 cell = int2(index % 2, index / 2);
    float2 pos = sc.xy * size;
    float2 lo = (float2)(cell * tile);
    float2 hi = min(lo + tile, size);
    return all(pos >= lo) && all(pos < hi);
}

float4 UCPcssSphere(int index)
{
    float3 center;
    if (index == 0) center = _CascadeShadowSplitSpheres0.xyz;
    else if (index == 1) center = _CascadeShadowSplitSpheres1.xyz;
    else if (index == 2) center = _CascadeShadowSplitSpheres2.xyz;
    else center = _CascadeShadowSplitSpheres3.xyz;
    return float4(center, _CascadeShadowSplitSphereRadii[index]);
}

float3 UCPcssReconstructWorld(float3 sc, float4x4 mat)
{
    // Directional shadow matrices have orthogonal scaled rows.
    // Undo their translation and scale to recover the receiver position.
    float3 a = mat[0].xyz;
    float3 b = mat[1].xyz;
    float3 c = mat[2].xyz;
    float3 local = sc - float3(mat[0].w, mat[1].w, mat[2].w);
    return a * (local.x / max(dot(a, a), 1e-20)) +
           b * (local.y / max(dot(b, b), 1e-20)) +
           c * (local.z / max(dot(c, c), 1e-20));
}

half UCPcssSampleCascade(float3 sc, half strength, int index, float2 size, int tile)
{
    int2 cell = int2(index % 2, index / 2);
    int2 lo = cell * tile;
    int2 hi = min(lo + tile, (int2)size) - 1;
    float4x4 mat = _MainLightWorldToShadow[index];
    float depthScale = max(length(mat[2].xyz), 1e-8);
    float pixelsPerMeter = max(length(mat[0].xyz) * size.x, 1e-5);
    float bias = _UCPCSSConfig.z / pixelsPerMeter;
    float2 pos = sc.xy * size;
    int searchCount = (int)_UCPCSSQuality.x;
    int filterCount = (int)_UCPCSSQuality.y;
    float limit = _UCPCSSConfig.y;
    float search = min(limit, max(1.0, _UCPCSSQuality.z * pixelsPerMeter * _UCPCSSConfig.x));
    float total = 0.0;
    int hits = 0;
    #if UNITY_REVERSED_Z
        const float direction = 1.0;
    #else
        const float direction = -1.0;
    #endif
    [loop] for (int i = 0; i < searchCount; ++i)
    {
        int2 p = clamp((int2)floor(pos + UCPcssDisk(i, searchCount) * search), lo, hi);
        float z = _MainLightShadowmapTexture.Load(int3(p, 0)).r;
        float gap = direction * (z - sc.z) / depthScale;
        if (gap > bias)
        {
            total += gap;
            hits++;
        }
    }

    float radius = clamp(total / max(1, hits) * pixelsPerMeter * _UCPCSSConfig.x, 0.0, limit);
    if (_UCPCSSQuality.w > 0.5) return (half)(1.0 - radius / limit);
    float lit = 0.0;
    int taps = radius < 0.35 ? 1 : filterCount;
    [loop] for (int j = 0; j < taps; ++j)
    {
        float2 uv = clamp(pos + UCPcssDisk(j, taps) * radius, lo + 0.5, hi + 0.5) / size;
        lit += _MainLightShadowmapTexture.SampleCmpLevelZero(sampler_LinearClampCompare,
            uv, saturate(sc.z + direction * bias * depthScale));
    }
    return (half)lerp(1.0, lit / taps, strength);
}

half UCPcssEvaluate(float3 sc, half strength)
{
    if (sc.z <= 0.0 || sc.z >= 1.0 || any(sc.xy < 0.0) || any(sc.xy >= 1.0))
        return 1.0h;

    uint width, height;
    _MainLightShadowmapTexture.GetDimensions(width, height);
    float2 size = float2(width, height);
    if (min(width, height) < 8u) return 1.0h;

    int cascades = clamp((int)_UCPCSSConfig.w, 1, 4);
    int tile = (int)width / (cascades > 1 ? 2 : 1);
    int2 cell = (int2)floor(sc.xy * size / tile);
    int index = cell.x + 2 * cell.y;
    if (index < 0 || index >= cascades || !UCPcssValidCoord(sc, index, size, tile))
        return 1.0h;

    // Debug mode uses different grayscale attenuation for each cascade.
    if (_UCPCSSCascade.y > 0.5)
        return (half)(0.25 + 0.20 * index);

    half primary = UCPcssSampleCascade(sc, strength, index, size, tile);
    float blendFraction = clamp(_UCPCSSCascade.x, 0.0, 0.4);
    [branch] if (blendFraction > 0.0 && index + 1 < cascades)
    {
        float3 positionWS = UCPcssReconstructWorld(sc, _MainLightWorldToShadow[index]);
        float4 sphere = UCPcssSphere(index);
        float3 delta = positionWS - sphere.xyz;
        float relativeDistance = sqrt(dot(delta, delta) / max(sphere.w, 1e-8));
        float blend = smoothstep(1.0 - blendFraction, 1.0, relativeDistance);
        [branch] if (blend > 0.001 && sphere.w > 0.0)
        {
            // Search later cascades for one that covers this receiver.
            // Sample it only within the transition region.
            [loop] for (int next = index + 1; next < cascades; ++next)
            {
                float4 nextSphere = UCPcssSphere(next);
                float3 nextDelta = positionWS - nextSphere.xyz;
                if (nextSphere.w <= 0.0 || dot(nextDelta, nextDelta) >= nextSphere.w)
                    continue;
                float3 nextSC = mul(_MainLightWorldToShadow[next], float4(positionWS, 1.0)).xyz;
                if (!UCPcssValidCoord(nextSC, next, size, tile))
                    continue;
                half secondary = UCPcssSampleCascade(nextSC, strength, next, size, tile);
                return lerp(primary, secondary, (half)blend);
            }
        }
    }
    return primary;
}
#endif
";
    }
}
