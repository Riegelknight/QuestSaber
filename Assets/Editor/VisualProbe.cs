// ==============================================================================
//  VisualProbe - renders the stage look in the EDITOR exactly like the game sets it up,
//  so the look can be checked from images BEFORE anyone puts the headset on.
// ==============================================================================
//  Same chain as EnvironmentDirector: stage root with the environment scene under it,
//  room-fixed bloomfog capture camera (child of the root, 2 m high), _BloomfogCaptureVP /
//  _BloomfogCaptureV, fog globals, black ambient and black fallback reflection, lights set through
//  the stage's real LightHandlers (laser = colour x LightEmission, glow = colour).
//
//  Per environment it writes to Logs/VisualProbe/<env>/:
//    1_front.png      player view, lights on
//    2_floor.png      looking down at the floor/track (reflections)
//    3_room40.png     stage rotated 40 deg (room turned with the stick), same view:
//                     glow and reflections must stay ON the stage
//    4_lights_off.png all lights off: must be black
//    5_fog.png        the blurred glow buffer itself
//    6_capture_raw.png what the glow camera sees (HDR, tonemapped)
//    7_notes.png      real notes (NoteView meshes + materials) in front of the player
//    8_play.png       both sabers (SaberView) + notes + player platform, lights on; 9_play_dark.png lights off
//  plus stats.txt (average / max brightness, lit share).
//
//  Headless (NO -nographics - a real GPU is required), started by the watcher:
//    Unity.exe -batchmode -quit -projectPath <p> -executeMethod QuestSaber.EditorTools.VisualProbe.Run
//              [-probeEnv DefaultEnvironment,MonstercatEnvironment]
// ==============================================================================
using System;
using System.IO;
using System.Reflection;
using System.Text;
using QuestSaber.Environment;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

namespace QuestSaber.EditorTools
{
    public static class VisualProbe
    {
        private const int Size = 1024;
        private const string OutRoot = "Logs/VisualProbe";
        // Same values as EnvironmentDirector
        private const float FogAttenuation = 1000f, FogOffset = 0f, FogHeight = 25f, FogStartY = -80f;
        private const float CaptureCamHeight = 2.0f;
        private const int LightGlowLayer = 11;

        private static readonly Color Red = new Color(0.85f, 0.08f, 0.10f, 1f);
        private static readonly Color Blue = new Color(0.10f, 0.25f, 0.90f, 1f);

        public static void Run()
        {
            string envArg = Arg("-probeEnv") ?? "DefaultEnvironment,MonstercatEnvironment";
            var all = new StringBuilder();
            foreach (string env in envArg.Split(','))
            {
                var log = new StringBuilder();
                string dir = Path.Combine(OutRoot, env.Trim());
                Directory.CreateDirectory(dir);
                try { ProbeEnvironment(env.Trim(), dir, log); }
                catch (Exception ex) { log.AppendLine("EXCEPTION: " + ex); }
                File.WriteAllText(Path.Combine(dir, "stats.txt"), log.ToString());
                all.AppendLine("== " + env).Append(log);
            }
            Debug.Log("[VisualProbe]\n" + all);
        }

        private static void ProbeEnvironment(string env, string dir, StringBuilder log)
        {
            // The editor runs the PC quality level (another URP asset WITHOUT the Bloomfog feature):
            // use the level the Quest uses.
            QualitySettings.SetQualityLevel(AndroidQualityLevel(), true);
            log.AppendLine($"quality level {QualitySettings.GetQualityLevel()} pipeline={QualitySettings.renderPipeline?.name}");
            var main = EditorSceneManager.OpenScene("Assets/Scenes/SampleScene.unity", OpenSceneMode.Single);
            var envScene = EditorSceneManager.OpenScene("Assets/ArcViewerEnvironmentScenes/" + env + ".unity", OpenSceneMode.Additive);
            log.AppendLine($"scene {env} valid={envScene.IsValid()}");
            // The game's own camera rig must not interfere: switch off every scene camera.
            foreach (var c in UnityEngine.Object.FindObjectsByType<Camera>(FindObjectsInactive.Include)) c.enabled = false;

            // Stage root (= EnvironmentDirector._root) with the environment under it
            var root = new GameObject("[Probe Stage Root]").transform;
            foreach (var go in envScene.GetRootGameObjects()) go.transform.SetParent(root, true);
            SceneManager.MoveGameObjectToScene(root.gameObject, main);

            // Ambient black (EnvironmentDirector.ForceBlackAmbient)
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = Color.black;
            RenderSettings.ambientSkyColor = Color.black;
            RenderSettings.ambientEquatorColor = Color.black;
            RenderSettings.ambientGroundColor = Color.black;
            RenderSettings.ambientIntensity = 0f;
            var black = new Cubemap(1, TextureFormat.RGBA32, false);
            for (int f = 0; f < 6; f++) black.SetPixel((CubemapFace)f, 0, 0, Color.black);
            black.Apply();
            RenderSettings.defaultReflectionMode = DefaultReflectionMode.Custom;
            RenderSettings.customReflectionTexture = black;
            RenderSettings.reflectionIntensity = 0f;
            DynamicGI.UpdateEnvironment();

            Shader.SetGlobalFloat("_CustomFogAttenuation", 1f / FogAttenuation);
            Shader.SetGlobalFloat("_CustomFogOffset", FogOffset);
            Shader.SetGlobalFloat("_CustomFogHeightFogHeight", FogHeight);
            Shader.SetGlobalFloat("_CustomFogHeightFogStartY", FogStartY);
            Shader.SetGlobalFloat("_RoomScale", 1f);
            Shader.SetGlobalVector("_RoomAnchorPos", Vector3.zero);

            // Player view = main camera (Bloomfog.OnCameraPreCull reads Camera.main)
            var viewGo = new GameObject("[Probe View]") { tag = "MainCamera" };
            var view = viewGo.AddComponent<Camera>();
            view.clearFlags = CameraClearFlags.SolidColor;
            view.backgroundColor = Color.black;
            view.allowHDR = false;               // like the game's main camera
            view.allowMSAA = false;
            view.fieldOfView = 90f;              // about one Quest 3 eye
            view.nearClipPlane = 0.05f;
            view.farClipPlane = 1000f;
            view.enabled = true;   // Camera.main only finds enabled cameras (Bloomfog.OnCameraPreCull needs it)
            var vd = view.GetUniversalAdditionalCameraData();
            vd.allowXRRendering = false;
            vd.renderPostProcessing = false;     // no post on the main camera (EnvironmentDirector)
            var viewRt = new RenderTexture(Size, Size, 24, RenderTextureFormat.ARGB32) { antiAliasing = 4 };   // device: MSAA 4x
            view.targetTexture = viewRt;
            view.aspect = 1f;

            // Room-fixed capture camera (EnvironmentDirector.EnsureCaptureCamera)
            var capGo = new GameObject("[Probe Capture]");
            capGo.transform.SetParent(root, false);
            capGo.transform.localPosition = new Vector3(0f, CaptureCamHeight, 0f);
            capGo.transform.localRotation = Quaternion.identity;
            var cap = capGo.AddComponent<Camera>();
            cap.enabled = false;
            cap.clearFlags = CameraClearFlags.SolidColor;
            cap.backgroundColor = Color.black;
            cap.allowHDR = true;
            cap.allowMSAA = false;
            cap.cullingMask = EnvironmentDirector.CaptureMask;
            cap.nearClipPlane = 0.05f;
            cap.farClipPlane = 1000f;
            var cd = cap.GetUniversalAdditionalCameraData();
            cd.allowXRRendering = false;
            cd.renderPostProcessing = false;
            var capRt = new RenderTexture(Mathf.RoundToInt(512 * view.aspect), 512, 24, RenderTextureFormat.DefaultHDR);
            cap.targetTexture = capRt;
            cap.aspect = view.aspect;
            Bloomfog.CaptureCamera = cap;
            Bloomfog.Enabled = true;
            Bloomfog.Quality = 1;

            // Live reflection probe (EnvironmentDirector.EnsureReflectionProbe)
            EnvironmentDirector.CreateGlowSky(root);   // same glow dome as the game
            EnvironmentDirector.CreatePlayerPlatform(root);   // same player platform as the game
            var lights = SetupLights(log);
            int[] perLayer = new int[32];
            foreach (var r in UnityEngine.Object.FindObjectsByType<Renderer>(FindObjectsInactive.Include))
                if (r.enabled && r.gameObject.activeInHierarchy) perLayer[r.gameObject.layer]++;
            var layers = new StringBuilder();
            for (int l = 0; l < 32; l++) if (perLayer[l] > 0) layers.Append(l).Append('=').Append(perLayer[l]).Append(' ');
            log.AppendLine("active renderers per layer: " + layers);
            int glowLayer = 0, glowNull = 0;
            foreach (var l in lights) { if (l.Glow == null) glowNull++; else if (l.Glow.gameObject.layer == LightGlowLayer) glowLayer++; }
            log.AppendLine($"glow renderers on layer {LightGlowLayer}: {glowLayer}, handlers without glow renderer: {glowNull}");

            void Shot(string name, Vector3 pos, Vector3 euler, float roomYaw, bool lightsOn)
            {
                root.rotation = Quaternion.Euler(0f, roomYaw, 0f);
                SetLights(lights, lightsOn);
                viewGo.transform.SetPositionAndRotation(pos, Quaternion.Euler(euler));
                cap.Render();                                  // Bloomfog pass (PreCull sets FOV + ratio)
                var fog = Bloomfog.OutputTexture;
                if (name.StartsWith("1_")) log.AppendLine("bloomfog status: " + Bloomfog.Status);
                Shader.SetGlobalTexture("_BloomfogTex", fog != null ? fog : Texture2D.blackTexture);
                Shader.SetGlobalMatrix("_BloomfogCaptureVP", cap.projectionMatrix * cap.worldToCameraMatrix);
                Shader.SetGlobalMatrix("_BloomfogCaptureV", cap.worldToCameraMatrix);
                view.Render();
                Save(viewRt, Path.Combine(dir, name), log);
                if (name.StartsWith("1_") && fog is RenderTexture fogRt) Save(fogRt, Path.Combine(dir, "5_fog.png"), log);
                if (name.StartsWith("1_")) Save(capRt, Path.Combine(dir, "6_capture_raw.png"), log);
            }

            Vector3 eye = new Vector3(0f, 1.7f, 0f);
            Shot("1_front.png", eye, new Vector3(8f, 0f, 0f), 0f, true);
            Shot("2_floor.png", eye, new Vector3(50f, 0f, 0f), 0f, true);
            Shot("3_room40.png", eye, new Vector3(8f, 0f, 0f), 40f, true);
            Shot("4_lights_off.png", eye, new Vector3(8f, 0f, 0f), 0f, false);

            // Notes in front of the player (real meshes + materials of NoteView), lights on
            var notes = new GameObject("[Probe Notes]").transform;
            notes.SetParent(root, false);
            var mesh = QuestSaber.NoteView.CachedBodyMeshArrowed;
            for (int i = 0; i < 4; i++)
            {
                bool red = i % 2 == 0;
                var n = new GameObject("Note" + i);
                n.layer = GameConfig.NoteLayer;
                n.transform.SetParent(notes, false);
                n.transform.localPosition = new Vector3(-0.6f + 0.4f * i, 1.0f + 0.25f * (i % 2), 1.8f);
                n.transform.localRotation = Quaternion.Euler(0f, 0f, i * 90f);
                n.transform.localScale = Vector3.one * 0.8f;
                n.AddComponent<MeshFilter>().sharedMesh = mesh;
                n.AddComponent<MeshRenderer>().sharedMaterials = red
                    ? new[] { QuestSaber.NoteView.BodyMaterialRed, QuestSaber.NoteView.ArrowMaterialRed }
                    : new[] { QuestSaber.NoteView.BodyMaterialBlue, QuestSaber.NoteView.ArrowMaterialBlue };
            }
            log.AppendLine("note mesh: " + (mesh != null ? mesh.name + " sub=" + mesh.subMeshCount : "null"));
            Shot("7_notes.png", eye, new Vector3(20f, 0f, 0f), 0f, true);

            // Playing view: both sabers held in front, notes coming in (the blades light the stage near them)
            var leftAnchor = new GameObject("[Probe Left Hand]").transform;
            var rightAnchor = new GameObject("[Probe Right Hand]").transform;
            leftAnchor.SetPositionAndRotation(new Vector3(-0.35f, 1.25f, 0.7f), Quaternion.Euler(-40f, -20f, 25f));
            rightAnchor.SetPositionAndRotation(new Vector3(0.35f, 1.25f, 0.7f), Quaternion.Euler(-55f, 25f, -20f));
            SaberView.Build(SaberSide.Left, leftAnchor, null, Red).PublishLight();
            SaberView.Build(SaberSide.Right, rightAnchor, null, Blue).PublishLight();
            // The open scene's hand rig (Meta pinch cursor) sits at the origin in the editor: hide it.
            foreach (var r in UnityEngine.Object.FindObjectsByType<Renderer>(FindObjectsSortMode.None))
                if (r.name == "Pinch Visual") r.enabled = false;
            log.AppendLine($"saber light L col={Shader.GetGlobalVector("_SaberLightColL")} base={Shader.GetGlobalVector("_SaberLightBaseL")} tip={Shader.GetGlobalVector("_SaberLightTipL")}");
            Shot("8_play.png", eye, new Vector3(15f, 0f, 0f), 0f, true);
            Shot("9_play_dark.png", eye, new Vector3(15f, 0f, 0f), 0f, false);
            Shot("10_saber_floor.png", eye, new Vector3(55f, 0f, 0f), 0f, false);
            SaberView.ClearLight(SaberSide.Left);
            SaberView.ClearLight(SaberSide.Right);
            UnityEngine.Object.DestroyImmediate(leftAnchor.gameObject);
            UnityEngine.Object.DestroyImmediate(rightAnchor.gameObject);
            UnityEngine.Object.DestroyImmediate(notes.gameObject);
            log.AppendLine($"capture fov={cap.fieldOfView:0}");
        }

        /// <summary>The quality level the Android build uses (ProjectSettings/QualitySettings.asset).</summary>
        private static int AndroidQualityLevel()
        {
            var text = File.ReadAllText("ProjectSettings/QualitySettings.asset");
            var m = System.Text.RegularExpressions.Regex.Match(text, @"Android: (\d+)");
            return m.Success ? int.Parse(m.Groups[1].Value) : 1;
        }

        private struct ProbeLight { public MeshRenderer Laser, Glow; public float Emission, GlowMult; public Color Color; }

        /// <summary>The stage's LightHandlers drive the laser (core) and glow renderers. Their private
        /// fields are read here so the probe colours the same renderers as the game does.</summary>
        private static ProbeLight[] SetupLights(StringBuilder log)
        {
            const BindingFlags F = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
            var handlers = UnityEngine.Object.FindObjectsByType<LightHandler>(FindObjectsInactive.Include);
            var list = new ProbeLight[handlers.Length];
            for (int i = 0; i < handlers.Length; i++)
            {
                var h = handlers[i];
                list[i] = new ProbeLight
                {
                    Laser = typeof(LightHandler).GetField("meshRenderer", F).GetValue(h) as MeshRenderer,
                    Glow = typeof(LightHandler).GetField("glowRenderer", F).GetValue(h) as MeshRenderer,
                    Emission = h.emissionMult,
                    GlowMult = h.glowMult,
                    Color = (h.id & 1) == 0 ? Red : Blue
                };
            }
            log.AppendLine($"light handlers: {handlers.Length}");
            return list;
        }

        private static void SetLights(ProbeLight[] lights, bool on)
        {
            var block = new MaterialPropertyBlock();
            foreach (var l in lights)
            {
                Color c = on ? l.Color : Color.clear;
                if (l.Laser != null)
                {
                    block.Clear();
                    block.SetFloat("_ColorMult", l.Emission);
                    block.SetColor("_LaserColor", EnvironmentLightManager.GetLaserColor(c));
                    l.Laser.SetPropertyBlock(block);
                }
                if (l.Glow != null)
                {
                    block.Clear();
                    block.SetFloat("_ColorMult", l.GlowMult);
                    block.SetColor("_LaserColor", EnvironmentLightManager.GetLaserGlowColor(c));
                    l.Glow.SetPropertyBlock(block);
                }
            }
        }

        private static void Save(RenderTexture rt, string path, StringBuilder log)
        {
            // HDR targets (R11G11B10 / half) are copied into a plain float target first:
            // ReadPixels straight from them returned zeros (the capture looked empty).
            var readable = RenderTexture.GetTemporary(rt.width, rt.height, 0, RenderTextureFormat.ARGBFloat, RenderTextureReadWrite.Linear);
            Graphics.Blit(rt, readable);
            var prev = RenderTexture.active;
            RenderTexture.active = readable;
            var tex = new Texture2D(rt.width, rt.height, TextureFormat.RGBAFloat, false, true);
            tex.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0);
            tex.Apply(false);
            RenderTexture.active = prev;
            RenderTexture.ReleaseTemporary(readable);
            var px = tex.GetPixels();
            float sum = 0f, max = 0f; int lit = 0, white = 0;
            var outPx = new Color32[px.Length];
            for (int i = 0; i < px.Length; i++)
            {
                var c = px[i];
                float v = Mathf.Max(c.r, Mathf.Max(c.g, c.b));
                sum += v; if (v > max) max = v;
                if (v > 0.05f) lit++;
                if (Mathf.Min(c.r, Mathf.Min(c.g, c.b)) > 0.85f) white++;
                // HDR buffers (glow) are shown tonemapped so the PNG shows their shape
                var d = rt.format != RenderTextureFormat.ARGB32 ? new Color(c.r / (1 + c.r), c.g / (1 + c.g), c.b / (1 + c.b)) : c;
                outPx[i] = new Color(Mathf.Clamp01(d.r), Mathf.Clamp01(d.g), Mathf.Clamp01(d.b), 1f);
            }
            var png = new Texture2D(rt.width, rt.height, TextureFormat.RGBA32, false);
            png.SetPixels32(outPx);
            png.Apply(false);
            File.WriteAllBytes(path, png.EncodeToPNG());
            log.AppendLine($"{Path.GetFileName(path)}: avg={sum / px.Length:0.000} max={max:0.00} lit={100f * lit / px.Length:0.0}% white={100f * white / px.Length:0.0}%");
            UnityEngine.Object.DestroyImmediate(tex);
            UnityEngine.Object.DestroyImmediate(png);
        }

        private static string Arg(string name)
        {
            var args = System.Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length - 1; i++)
                if (args[i] == name) return args[i + 1];
            return null;
        }
    }
}
