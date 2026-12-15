using System;
using System.IO;
using Ked.Animation.Core;
using Ked.Animation.Unity;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

namespace Ked.Animation.Demo
{
    // Scene-local demonstration. The package itself never creates a canvas, camera or input system.
    public sealed class KedRuntimeDemo : MonoBehaviour
    {
        [SerializeField] private Shader wipeShader = null;
        [SerializeField] private TextAsset animationJson = null;
        private DemoArt art;
        private static readonly string[] Scenes = { "Popup", "Surprise", "CounterStrike", "Diagonal", "Damage" };
        private static readonly int[] References = { 16, 12, 30, 5, 3 };
        private static string Samples => Path.Combine(Application.dataPath, "Production");
        private KedMotionSource source;
        private RectTransform mount;
        private Text revision;
        private int example;
        private bool edited, follow, capturing;
        private int swaps;
        private string PauseMarker => source != null ? "screen.swap" : "covered";

        private Font font;
        private RectTransform canvas;
        private Text clock;
        private Text mode;
        private Text direction;
        private Text hold;
        private Text marker;
        private Slider slider;
        private static readonly Color32 White = new Color32(246, 243, 232, 255);
        private static readonly Color32 Gold = new Color32(255, 199, 99, 255);
        private static readonly Color32 Ink = new Color32(24, 28, 46, 255);

        public KedAnimationPlayer Player { get; private set; }

        private void Start()
        {
            var cameraObject = new GameObject("Background", typeof(Camera));
            cameraObject.transform.SetParent(transform, false);
            var camera = cameraObject.GetComponent<Camera>();
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = Ink;
            camera.cullingMask = 0;
            camera.orthographic = true;
            if (EventSystem.current == null)
            {
                var events = new GameObject("UI input", typeof(EventSystem), typeof(InputSystemUIInputModule));
                events.transform.SetParent(transform, false);
            }

            canvas = Rect("Animation lab", null, 0, 0, 1600, 900);
            canvas.SetParent(transform, false);
            canvas.gameObject.AddComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
            var scaler = canvas.gameObject.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1600, 900);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;
            canvas.gameObject.AddComponent<GraphicRaycaster>();
            font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");

            bool production = Application.isEditor && File.Exists(Path.Combine(Samples, "Popup.motion.json"));
            var stage = Rect("Stage", canvas, 0, 28, production ? 1088 : 1440, 612);
            stage.gameObject.AddComponent<RectMask2D>();
            // Only the Editor verification project supplies the production folder.
            if (production)
            {
                ProductionControls(stage);
                return;
            }
            art = new DemoArt(wipeShader);
            Player = stage.gameObject.AddComponent<KedAnimationPlayer>();
            Player.Automatic = false;
            Player.Load(animationJson.text, art.Visuals);
            Player.MarkerCrossed += OnMarker;

            var ticket = Player.GetNode("ticket");
            Label(ticket, "K E D    /    MOTION PASS", -51, 91, 318, 19, Ink);
            Label(ticket, "ORBIT  01", -66, 28, 344, 57, Ink);
            Label(ticket, "ONE WAY      /      DUSK TO DAWN", -67, -94, 340, 17, Ink);
            Label(canvas, "KED", -665, 390, 110, 42, Gold);
            Label(canvas, "ANIMATION   /   RUNTIME", -442, 388, 360, 21, White);
            marker = Label(canvas, "", 442, 390, 550, 21, Gold, TextAnchor.MiddleRight);
            MakeControls();
            Restart();
        }


        private void ProductionControls(RectTransform stage)
        {
            mount = Rect("Production", stage, 0, 0, 1600, 900);
            mount.localScale = new Vector3(.68f, .68f, 1);
            Player = mount.gameObject.AddComponent<KedAnimationPlayer>();
            Player.Automatic = false;
            source = mount.gameObject.AddComponent<KedMotionSource>();
            Player.MarkerCrossed += OnMarker;
            Label(canvas, "KED   /   STUDIO", -614, 391, 205, 21, Gold);
            string[] titles = { "POPUP", "SURPRISE", "COUNTER", "WIPE", "DAMAGE" };
            for (int i = 0; i < titles.Length; i++)
            {
                int index = i;
                Button(-430 + i * 140, 130, titles[i], () => OpenExample(index, false), 391);
            }
            Button(275, 130, "CAPTURE", () => StartCoroutine(CaptureFrames()), 391);
            revision = Button(445, 194, "ORIGINAL", () => OpenExample(example, !edited), 391);
            Button(637, 166, "REFERENCE", () =>
            {
                Player.Pause();
                Player.Seek(References[example] / 30d);
                marker.text = "REFERENCE    /    " + Scenes[example];
            }, 391);
            marker = Label(canvas, "", 0, -289, 1420, 16, Gold, TextAnchor.MiddleCenter);
            MakeControls();
            Button(215, 130, "STEP  +1", () =>
            {
                Player.Pause();
                Player.Seek((Math.Floor(Player.Time * 30 + 1e-7) + 1) / 30);
            });
            OpenExample(0, false);
        }

        // Capture the Game view after UGUI and the shader have drawn, including the frame label.
        private System.Collections.IEnumerator CaptureFrames()
        {
            if (capturing || !Player.IsLoaded) yield break;
            string folder = Path.Combine(Application.persistentDataPath, "KED-M06", DateTime.UtcNow.ToString("yyyyMMdd-HHmmss-fff"));
            Directory.CreateDirectory(folder);
            var input = canvas.GetComponent<GraphicRaycaster>();
            double resume = Player.Time;
            bool wasFollowing = follow;
            int previousSwaps = swaps;
            string previousPause = Player.PauseAt;
            float previousSpeed = Player.Speed;
            capturing = true;
            input.enabled = false;
            mount.anchoredPosition = Vector2.zero;
            mode.text = "CAPTURE";
            revision.text = "REFERENCE";
            try
            {
                for (int i = 0; i < Scenes.Length; i++)
                {
                    foreach (string suffix in new[] { "", "-Edit" })
                    {
                        string name = Scenes[i] + suffix;
                        source.Load(File.ReadAllText(Path.Combine(Samples, name + ".motion.json")), wipeShader, false);
                        int end = (int)Math.Round(Player.Duration * 30);
                        var frames = name == "Diagonal"
                            ? new[] { 0, References[i], 8, 11, 12, 15, end }
                            : new[] { 0, References[i], end };
                        foreach (var wait in Capture(folder, name, frames)) yield return wait;
                    }
                }
                foreach (string name in new[] { "GoldenHour", "GoldenHour-Rig", "Landing-Revised" })
                {
                    source.Load(File.ReadAllText(Path.Combine(Application.dataPath, name + ".motion.json")), wipeShader, false);
                    var frames = name switch
                    {
                        "GoldenHour" => new[] { 22, 38, 103, 104, 105, 106, 107, 108, 109, 110, 111 },
                        "GoldenHour-Rig" => new[] { 22, 38 },
                        _ => new[] { 14 }
                    };
                    foreach (var wait in Capture(folder, name, frames)) yield return wait;
                }
                Debug.Log("KED Motion captures: " + folder);
            }
            finally
            {
                capturing = false;
                if (input != null) input.enabled = true;
                if (Player != null && isActiveAndEnabled)
                {
                    OpenExample(example, edited);
                    Player.Pause();
                    Player.Seek(resume);
                    follow = wasFollowing;
                    swaps = previousSwaps;
                    Player.PauseAt = previousPause;
                    Player.Speed = previousSpeed;
                }
            }
        }

        private System.Collections.Generic.IEnumerable<WaitForEndOfFrame> Capture(string folder, string name, int[] frames)
        {
            foreach (int f in frames)
            {
                slider.maxValue = (float)Player.Duration;
                Player.Seek(f / 30d);
                slider.SetValueWithoutNotify((float)Player.Time);
                marker.text = name;
                clock.text = $"{f:000} f";
                yield return new WaitForEndOfFrame();
                var screen = new Texture2D(Screen.width, Screen.height, TextureFormat.RGB24, false);
                try
                {
                    screen.ReadPixels(new Rect(0, 0, Screen.width, Screen.height), 0, 0);
                    File.WriteAllBytes(Path.Combine(folder, $"{name}-{f:00}f.png"), screen.EncodeToPNG());
                }
                finally { Destroy(screen); }
            }
        }

        private void OpenExample(int index, bool useEdit)
        {
            string title = Scenes[index] + (useEdit ? "-Edit" : "");
            try
            {
                bool compare = Player.IsLoaded && index == example && useEdit != edited;
                double fraction = compare ? Player.Time / Player.Duration : 0;
                source.Load(File.ReadAllText(Path.Combine(Samples, title + ".motion.json")), wipeShader, false);
                example = index;
                edited = useEdit;
                follow = false;
                mount.anchoredPosition = Vector2.zero;
                Player.PauseAt = index == 3 ? PauseMarker : "";
                Player.Speed = 1;
                slider.maxValue = (float)Player.Duration;
                revision.text = useEdit ? "EDIT   >   ORIGINAL" : "ORIGINAL   >   EDIT";
                swaps = 0;
                if (compare) Player.Seek(fraction * Player.Duration);
                else Player.Restart();
                marker.text = title;
            }
            catch (Exception ex)
            {
                marker.text = "LOAD FAILED    /    " + title;
                Debug.LogException(ex);
            }
        }

        private void MakeControls()
        {
            var bar = Rect("Timeline", canvas, 0, -316, 1440, 40);
            slider = bar.gameObject.AddComponent<Slider>();
            slider.maxValue = Player.IsLoaded ? (float)Player.Duration : 1;
            var area = Panel(bar, "Track", 0, 0, 1440, 9, new Color32(69, 77, 107, 255));
            area.raycastTarget = true;
            var hit = bar.gameObject.AddComponent<Image>();
            hit.color = Color.clear;
            var fill = Panel(area.rectTransform, "Elapsed", 0, 0, 0, 0, Gold);
            fill.rectTransform.anchorMin = Vector2.zero;
            fill.rectTransform.anchorMax = Vector2.one;
            slider.fillRect = fill.rectTransform;
            var handle = Panel(bar, "Cursor", 0, 0, 14, -10, White);
            slider.handleRect = handle.rectTransform;
            slider.targetGraphic = handle;
            slider.onValueChanged.AddListener(t =>
            {
                if (capturing) return;
                Player.Seek(t);
                marker.text = "SEEK    /    NO EVENTS";
            });
            mode = Button(-633, 174, "PAUSE", () =>
            {
                if (Player.IsPlaying) Player.Pause();
                else if (ReachedEnd()) Restart();
                else Player.Play();
            });
            Button(-435, 180, "RESTART", Restart);
            direction = Button(-237, 176, "REVERSE", () =>
            {
                Player.Speed = -Player.Speed;
                if (ReachedEnd()) Restart();
                else Player.Play();
            });
            hold = Button(2, 262, "HOLD AT COVER", () =>
            {
                if (source != null && example == 1) follow = !follow;
                else if (source == null || example == 3) Player.PauseAt = string.IsNullOrEmpty(Player.PauseAt) ? PauseMarker : "";
            });
            clock = Label(canvas, "", 488, -386, 460, 25, White, TextAnchor.MiddleRight);
        }

        private void Restart()
        {
            Player.Restart();
            swaps = 0;
            marker.text = source == null ? "01    /    DUSK TO DAWN" : Scenes[example];
        }

        private void OnMarker(MarkerHit hit)
        {
            if (!hit.Reverse && hit.Marker.Name == "screen.swap") swaps++;
            marker.text = hit.Marker.Name.ToUpperInvariant() + "    /    " + hit.Time.ToString("0.00") + " s";
        }

        private bool ReachedEnd() => Player.Speed > 0 ? Player.Time >= Player.Duration : Player.Time <= 0;

        private void Update()
        {
            if (Player == null || !Player.IsPlaying) return;
            Player.Tick(Time.unscaledDeltaTime);
            if (source == null && !Player.IsPlaying && ReachedEnd()) Restart();
        }

        private void LateUpdate()
        {
            if (capturing || Player == null || !Player.IsLoaded) return;
            slider.SetValueWithoutNotify((float)Player.Time);
            mode.text = Player.IsPlaying ? "PAUSE" : "PLAY";
            direction.text = Player.Speed < 0 ? "FORWARD" : "REVERSE";
            hold.text = string.IsNullOrEmpty(Player.PauseAt) ? "HOLD AT COVER" : "HOLD AT COVER   ON";
            if (source != null)
            {
                if (example == 1)
                {
                    hold.text = follow ? "HOST MOTION   ON" : "HOST MOTION   OFF";
                    mount.anchoredPosition = follow ? new Vector2(128 * Mathf.Sin((float)Player.Time * 5), 0) : Vector2.zero;
                }
                else if (example == 3)
                {
                    bool after = Player.Frame.Pose[new ChannelId("screen.stage", "screen.side")].Number > .5f;
                    marker.text = (after ? "B" : "A") + "    /    FORWARD SWAPS   " + swaps;
                }
                else hold.text = "HOLD AT COVER    -";
            }
            int fps = source == null ? 24 : 30;
            clock.text = $"{Player.Time:0.00} s    /    {Player.Duration:0.00} s       {Math.Floor(Player.Time * fps + 1e-7):000} f";
        }

        private static RectTransform Rect(string name, Transform parent, float x, float y, float width, float height)
        {
            var rect = (RectTransform)new GameObject(name, typeof(RectTransform)).transform;
            rect.SetParent(parent, false);
            rect.anchoredPosition = new Vector2(x, y);
            rect.sizeDelta = new Vector2(width, height);
            return rect;
        }

        private static Image Panel(Transform parent, string name, float x, float y, float w, float h, Color color)
        {
            var image = Rect(name, parent, x, y, w, h).gameObject.AddComponent<Image>();
            image.raycastTarget = false;
            image.color = color;
            return image;
        }

        private Text Label(Transform parent, string content, float x, float y, float width, int size,
            Color color, TextAnchor alignment = TextAnchor.MiddleLeft)
        {
            var label = Rect("Label", parent, x, y, width, size * 1.6f).gameObject.AddComponent<Text>();
            label.raycastTarget = false;
            label.font = font;
            label.fontSize = size;
            label.fontStyle = FontStyle.Bold;
            label.color = color;
            label.alignment = alignment;
            label.text = content;
            return label;
        }

        private Text Button(float x, float width, string title, UnityEngine.Events.UnityAction action, float y = -386)
        {
            var panel = Panel(canvas, title, x, y, width, 62, new Color32(53, 60, 88, 255));
            panel.raycastTarget = true;
            var button = panel.gameObject.AddComponent<Button>();
            button.targetGraphic = panel;
            button.onClick.AddListener(action);
            return Label(panel.transform, title, 0, 0, width - 8, 18, White, TextAnchor.MiddleCenter);
        }

        private void OnDestroy()
        {
            if (Player != null)
            {
                Player.MarkerCrossed -= OnMarker;
                Player.Unload();
            }
            art?.Dispose();
        }
    }
}
