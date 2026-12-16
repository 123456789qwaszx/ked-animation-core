using System;
using System.Collections.Generic;
using Ked.Animation.Core;
using UnityEngine;
using Pose = Ked.Animation.Core.Pose;

namespace Ked.Animation.Unity
{
    /// <summary>One independent timeline under a host-owned RectTransform. All calls are on Unity's main thread.</summary>
    [DisallowMultipleComponent, RequireComponent(typeof(RectTransform))]
    public sealed class KedAnimationPlayer : MonoBehaviour
    {
        [SerializeField] private TextAsset animationJson = null;
        [SerializeField] private UnityVisuals visuals = new UnityVisuals();
        [SerializeField] private bool playOnLoad = true;
        [SerializeField] private bool automatic = true;
        [SerializeField] private bool unscaled = true;
        [SerializeField] private float speed = 1;
        [SerializeField] private string pauseAt = "";

        private readonly List<MarkerHit> hits = new List<MarkerHit>();
        private TimelinePlayer clock;
        private UnityRigView view;
        private int revision;
        private bool ticking;

        public event Action<MarkerHit> MarkerCrossed;
        public bool IsLoaded => clock != null;
        public bool IsPlaying => clock != null && clock.Playing;
        public double Time => clock?.Time ?? 0;
        public double Duration => clock?.Duration ?? 0;
        public RigFrame Frame => RequireClock().Frame;
        public bool Automatic { get => automatic; set => automatic = value; }
        public bool Unscaled { get => unscaled; set => unscaled = value; }
        public string PauseAt { get => pauseAt; set => pauseAt = value; }
        public float Speed
        {
            get => speed;
            set
            {
                if (float.IsNaN(value) || float.IsInfinity(value)) throw new ArgumentOutOfRangeException(nameof(value));
                speed = value;
                if (clock != null) clock.Speed = value;
            }
        }

        private void Awake()
        {
            if (animationJson != null && !IsLoaded)
                Load(animationJson.text, visuals, playOnLoad);
        }

        private void Update()
        {
            if (automatic && IsPlaying) Tick(unscaled ? UnityEngine.Time.unscaledDeltaTime : UnityEngine.Time.deltaTime);
        }

        public void Load(string json, UnityVisuals resources, bool play = false, double? duration = null) =>
            Load(AnimationJson.Deserialize(json), resources, play, duration);

        public void Load(AnimationAsset asset, UnityVisuals resources, bool play = false, double? duration = null)
        {
            if (resources == null) throw new ArgumentNullException(nameof(resources));
            var next = new TimelinePlayer(asset, duration) { Speed = speed, PauseAt = pauseAt };
            if (play) next.Restart();
            var replacement = new UnityRigView((RectTransform)transform, next, resources);
            revision++;
            view?.Dispose();
            view = replacement;
            clock = next;
            view.Show();
        }

        public RectTransform GetNode(string id) =>
            view != null ? view.GetNode(id) : throw new InvalidOperationException("No animation is loaded.");

        public void Play() => RequireClock().Play();
        public void Pause() => RequireClock().Pause();

        public void Restart(Pose controls = null)
        {
            RequireClock().Restart(controls);
            revision++;
            view.Apply(clock.Frame);
        }

        public void Stop()
        {
            Pause();
            Seek(0);
        }

        public void Seek(double seconds, Pose controls = null)
        {
            RequireClock().Seek(seconds, controls);
            revision++;
            view.Apply(clock.Frame);
        }

        public void Tick(double deltaSeconds, Pose controls = null)
        {
            if (ticking) throw new InvalidOperationException("A marker callback cannot recursively advance the clock.");
            var player = RequireClock();
            player.Speed = speed;
            player.PauseAt = pauseAt;
            hits.Clear();
            ticking = true;
            try
            {
                if (!player.Advance(deltaSeconds, hits, controls)) return;
                view.Apply(player.Frame);
                // A host may replace or seek the asset from a callback. Drop the old traversal's tail.
                int current = revision;
                for (int i = 0; i < hits.Count && current == revision; i++)
                    MarkerCrossed?.Invoke(hits[i]);
            }
            finally { ticking = false; }
        }

        public void Unload()
        {
            revision++;
            view?.Dispose();
            view = null;
            clock = null;
        }

        private TimelinePlayer RequireClock() => clock ?? throw new InvalidOperationException("Load an animation first.");
        private void OnDestroy() => Unload();
    }
}
