using System;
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

            var stage = Rect("Stage", canvas, 0, 28, 1440, 612);
            stage.gameObject.AddComponent<RectMask2D>();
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


        private void MakeControls()
        {
            var bar = Rect("Timeline", canvas, 0, -316, 1440, 40);
            slider = bar.gameObject.AddComponent<Slider>();
            slider.maxValue = (float)Player.Duration;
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
                Player.PauseAt = string.IsNullOrEmpty(Player.PauseAt) ? "covered" : "");
            clock = Label(canvas, "", 488, -386, 460, 25, White, TextAnchor.MiddleRight);
        }

        private void Restart()
        {
            Player.Restart();
            marker.text = "01    /    DUSK TO DAWN";
        }

        private void OnMarker(MarkerHit hit)
        {
            marker.text = hit.Marker.Name.ToUpperInvariant() + "    /    " + hit.Time.ToString("0.00") + " s";
        }

        private bool ReachedEnd() => Player.Speed > 0 ? Player.Time >= Player.Duration : Player.Time <= 0;

        private void Update()
        {
            if (Player == null || !Player.IsPlaying) return;
            Player.Tick(Time.unscaledDeltaTime);
            if (!Player.IsPlaying && ReachedEnd()) Restart();
        }

        private void LateUpdate()
        {
            if (Player == null || !Player.IsLoaded) return;
            slider.SetValueWithoutNotify((float)Player.Time);
            mode.text = Player.IsPlaying ? "PAUSE" : "PLAY";
            direction.text = Player.Speed < 0 ? "FORWARD" : "REVERSE";
            hold.text = string.IsNullOrEmpty(Player.PauseAt) ? "HOLD AT COVER" : "HOLD AT COVER   ON";
            clock.text = $"{Player.Time:0.00} s    /    {Player.Duration:0.00} s       {Math.Floor(Player.Time * 24):000} f";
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

        private Text Button(float x, float width, string title, UnityEngine.Events.UnityAction action)
        {
            var panel = Panel(canvas, title, x, -386, width, 62, new Color32(53, 60, 88, 255));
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
