// ==============================================================================
//  VisualProbe - renders the ArcViewer look in the EDITOR and measures it.
// ==============================================================================
//  Why: the visual look (bloomfog capture -> _BloomfogTex -> platform shader) is a
//  chain of render steps that cannot be verified by reading code. This tool runs the
//  real pipeline (capture camera + Bloomfog renderer feature + main-camera view) in
//  the editor and writes brightness statistics per image region to Logs/VisualProbe/.
//
//  Headless (NO -nographics - a real GPU is required):
//    Unity.exe -batchmode -quit -projectPath <p> ^
//      -executeMethod QuestSaber.EditorTools.VisualProbe.Run ^
//      -logFile <p>/Logs/probe.log
//
//  Optional: -probeEnv DefaultEnvironment   (environment scene to load)
// ==============================================================================
using System;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace QuestSaber.EditorTools
{
    public static class VisualProbe
    {
        private const int Width = 640;
        private const int Height = 360;
        private const string OutDir = "Logs/VisualProbe";

        private static readonly StringBuilder Log = new StringBuilder();

        public static void Run()
        {
            Directory.CreateDirectory(OutDir);
            string env = Arg("-probeEnv") ?? "DefaultEnvironment";

            try
            {
                EditorSceneManager.OpenScene("Assets/Scenes/SampleScene.unity", OpenSceneMode.Single);
                var scene = EditorSceneManager.OpenScene(
                    "Assets/ArcViewerEnvironmentScenes/" + env + ".unity", OpenSceneMode.Additive);
                Log.AppendLine($"env scene loaded: {env} valid={scene.IsValid()}");

                Inventory();
                EmulateLightshow();
                SetFogGlobals();

                // ---------------- the player's view (main-camera stand-in) ----------------
                var viewGo = new GameObject("[Probe View]");
                viewGo.transform.position = new Vector3(0f, 1.6f, -1.5f);
                viewGo.transform.rotation =
                    Quaternion.LookRotation(new Vector3(0f, 0.9f, 6f) - viewGo.transform.position);
                var view = viewGo.AddComponent<Camera>();
                view.clearFlags = CameraClearFlags.SolidColor;
                view.backgroundColor = Color.black;
                view.allowHDR = true;
                view.allowMSAA = false;
                view.cullingMask = ~0;
                view.fieldOfView = 60f;
                view.nearClipPlane = 0.05f;
                view.farClipPlane = 400f;
                view.enabled = false;
                var vd = view.GetUniversalAdditionalCameraData();
                if (vd != null) { vd.allowXRRendering = false; vd.renderPostProcessing = false; }
                var viewRt = new RenderTexture(Width, Height, 24, RenderTextureFormat.DefaultHDR);
                view.targetTexture = viewRt;

                // ---- A) shader path test: feed a KNOWN fog texture ------------------
                // If the floor stays dark with a bright magenta fog, the problem is in the
                // platform shader; if it turns magenta, only the fog CONTENT is missing.
                var magenta = new Texture2D(8, 8, TextureFormat.RGBAFloat, false, true);
                var px = new Color[64];
                for (int i = 0; i < px.Length; i++) px[i] = new Color(1f, 0f, 1f, 1f);
                magenta.SetPixels(px);
                magenta.Apply(false);
                Shader.SetGlobalTexture("_BloomfogTex", magenta);
                Render(view);
                Stats("A view / magenta fog", viewRt);
                Save(viewRt, "A_view_magenta_fog.png");

                Shader.SetGlobalTexture("_BloomfogTex", Texture2D.blackTexture);
                Render(view);
                Stats("B view / black fog", viewRt);
                Save(viewRt, "B_view_black_fog.png");

                // ---- C) the real capture (only layer 11 = glow) ---------------------
                var captureGo = new GameObject("[Probe Capture]");
                captureGo.transform.position = new Vector3(0f, 2f, 0f);
                captureGo.transform.rotation = Quaternion.identity;
                var capture = captureGo.AddComponent<Camera>();
                capture.clearFlags = CameraClearFlags.SolidColor;
                capture.backgroundColor = Color.black;
                capture.allowHDR = true;
                capture.allowMSAA = false;
                capture.cullingMask = (1 << 11) | (1 << 8); // glow + sabers (see EnvironmentDirector)
                capture.fieldOfView = 80f;
                capture.nearClipPlane = 0.05f;
                capture.farClipPlane = 400f;
                capture.enabled = false;
                var cd = capture.GetUniversalAdditionalCameraData();
                if (cd != null) { cd.allowXRRendering = false; cd.renderPostProcessing = false; }

                Bloomfog.CaptureCamera = capture;
                Bloomfog.Enabled = true;
                Bloomfog.Quality = 1;

                var captureRt = new RenderTexture(Width, Height, 24, RenderTextureFormat.DefaultHDR);
                capture.targetTexture = captureRt;
                Render(capture);
                Log.AppendLine($"bloomfog: enabled={Bloomfog.Enabled} output=" +
                               $"{(Bloomfog.OutputTexture == null ? "null" : Bloomfog.OutputTexture.name)}");
                Stats("C capture (layer 11 raw)", captureRt);
                Save(captureRt, "C_capture_layer11.png");

                var fogTex = Bloomfog.OutputTexture;
                if (fogTex != null)
                {
                    Log.AppendLine($"fog output RT: {fogTex.width}x{fogTex.height}");
                    if (fogTex is RenderTexture fogRt)
                    {
                        Stats("D fog output RT", fogRt);
                        Save(fogRt, "D_fog_output.png");
                    }
                }
                else
                {
                    Log.AppendLine("fog output RT: (none)");
                }

                // Publish exactly like EnvironmentDirector.PublishBloomfogTexture (main
                // thread, before the main camera renders).
                Shader.SetGlobalTexture("_BloomfogTex", fogTex != null ? fogTex : Texture2D.blackTexture);
                var globalFog = Shader.GetGlobalTexture("_BloomfogTex");
                Log.AppendLine($"global _BloomfogTex = {(globalFog == null ? "null" : globalFog.GetType().Name + " '" + globalFog.name + "'")}");

                // ---- F) player view with the REAL fog ------------------------------
                Render(view);
                Stats("F view / real fog", viewRt);
                Save(viewRt, "F_view_real_fog.png");

                // ---- G) same, ambient forced to black (lights off target) -----------
                RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
                RenderSettings.ambientLight = Color.black;
                RenderSettings.ambientIntensity = 0f;
                DynamicGI.UpdateEnvironment();
                Render(view);
                Stats("G view / real fog + black ambient", viewRt);
                Save(viewRt, "G_view_real_fog_black_ambient.png");

                Log.AppendLine($"RenderSettings before probe: ambientMode={RenderSettings.ambientMode} " +
                               $"light={RenderSettings.ambientLight}");
            }
            catch (Exception ex)
            {
                Log.AppendLine("EXCEPTION: " + ex);
            }

            File.WriteAllText(Path.Combine(OutDir, "probe.txt"), Log.ToString());
            Debug.Log("[VisualProbe]\n" + Log);
        }

        private static void Inventory()
        {
            var renderers = UnityEngine.Object.FindObjectsByType<Renderer>(FindObjectsInactive.Include);
            int[] perLayer = new int[32];
            foreach (var r in renderers) perLayer[r.gameObject.layer]++;
            var counts = new StringBuilder();
            foreach (int l in new[] { 0, 7, 8, 9, 10, 11 })
                if (perLayer[l] > 0) counts.Append($"{l}={perLayer[l]} ");
            Log.AppendLine("renderers per layer: " + counts);

            int glow = 0;
            foreach (var r in renderers)
                if (r.gameObject.layer == 11 && r.enabled) glow++;
            Log.AppendLine($"enabled layer-11 glow renderers: {glow}");
        }

        /// <summary>LightHandler sets _LaserColor via MaterialPropertyBlock at runtime only.
        /// For the probe the emitters get realistic event colours (alpha 1 - the glow is NOT
        /// multiplied by LightEmission, only the laser CORE is) so the capture brightness
        /// matches the game.</summary>
        private static void EmulateLightshow()
        {
            int n = 0;
            var renderers = UnityEngine.Object.FindObjectsByType<Renderer>(FindObjectsInactive.Include);
            var block = new MaterialPropertyBlock();
            foreach (var r in renderers)
            {
                if (r.gameObject.layer != 11) continue;
                r.GetPropertyBlock(block);
                block.SetColor("_LaserColor", (n & 1) == 0
                    ? new Color(0.85f, 0.08f, 0.10f, 1f)
                    : new Color(0.10f, 0.25f, 0.90f, 1f));
                block.SetFloat("_ColorMult", 1f);
                r.SetPropertyBlock(block);
                n++;
            }
            Log.AppendLine($"emulated lightshow on {n} glow renderer(s)");
        }

        /// <summary>EnvironmentDirector.Awake sets the room fog globals; without them the
        /// height-fog math divides by zero (NaN) and every platform surface renders black
        /// regardless of the fog texture - which would make this probe lie.</summary>
        private static void SetFogGlobals()
        {
            const float fogAttenuation = 1000f;
            const float fogOffset = 0f;
            const float fogHeight = 25f;
            const float fogStartY = -80f;
            Shader.SetGlobalFloat("_CustomFogAttenuation", 1f / fogAttenuation);
            Shader.SetGlobalFloat("_CustomFogOffset", fogOffset);
            Shader.SetGlobalFloat("_CustomFogHeightFogHeight", fogHeight);
            Shader.SetGlobalFloat("_CustomFogHeightFogStartY", fogStartY);
            Shader.SetGlobalFloat("_RoomScale", 1f);
            Shader.SetGlobalVector("_RoomAnchorPos", Vector3.zero);
            Log.AppendLine("fog globals set (attenuation/offset/height/startY)");
        }

        private static void Render(Camera cam)
        {
            cam.Render();
            GL.Flush();
        }

        private static void Stats(string label, RenderTexture rt)
        {
            var prev = RenderTexture.active;
            RenderTexture.active = rt;
            var tex = new Texture2D(rt.width, rt.height, TextureFormat.RGBAFloat, false, true);
            tex.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0);
            tex.Apply(false);
            RenderTexture.active = prev;
            Stats(label, tex);
            UnityEngine.Object.DestroyImmediate(tex);
        }

        private static void Stats(string label, Texture2D tex)
        {
            Color[] px;
            try { px = tex.GetPixels(); }
            catch { Log.AppendLine($"{label}: not readable"); return; }

            // Whole image + the lower half (the floor/track area where the fake
            // reflections live) - a fog change is invisible in the whole-image average
            // because the lasers are overdriven HDR.
            float allSum = 0, allMax = 0, lowSum = 0, lowMax = 0;
            int allLit = 0, lowLit = 0, lowCount = 0;
            int w = tex.width;
            for (int y = 0; y < tex.height; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    var c = px[y * w + x];
                    float v = Mathf.Max(c.r, Mathf.Max(c.g, c.b));
                    allSum += v;
                    if (v > allMax) allMax = v;
                    if (v > 0.02f) allLit++;
                    if (y < tex.height / 2)
                    {
                        lowCount++;
                        lowSum += v;
                        if (v > lowMax) lowMax = v;
                        if (v > 0.02f) lowLit++;
                    }
                }
            }
            Log.AppendLine($"{label}: all avg={allSum / px.Length:0.0000} max={allMax:0.0} " +
                           $"lit={100f * allLit / px.Length:0.0}% | floor avg={lowSum / Mathf.Max(1, lowCount):0.0000} " +
                           $"max={lowMax:0.0} lit={100f * lowLit / Mathf.Max(1, lowCount):0.0}%");
        }

        private static void Save(RenderTexture rt, string name)
        {
            var prev = RenderTexture.active;
            RenderTexture.active = rt;
            var tex = new Texture2D(rt.width, rt.height, TextureFormat.RGB24, false, false);
            tex.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0);
            tex.Apply(false);
            RenderTexture.active = prev;
            File.WriteAllBytes(Path.Combine(OutDir, name), tex.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(tex);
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
