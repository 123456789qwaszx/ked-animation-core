#nullable enable
using System;
using System.Collections.Generic;

namespace Ked.Animation.Core
{
    /// <summary>Single-placement API for version 1 assets. New timelines group ClipInstances in TimelineLayer.</summary>
    public sealed class AnimationLayer : ClipInstance
    {
        public AnimationLayer(AnimationClip clip, double start = 0, double? length = null, double speed = 1,
            PlaybackMode playbackMode = PlaybackMode.Once, double weight = 1, double fadeIn = 0, double fadeOut = 0,
            bool holdEnd = false, MixMode? mode = null, FloatCurve? weightCurve = null,
            IEnumerable<ChannelId>? mask = null)
            : base(clip, start, length, speed, playbackMode, weight, fadeIn, fadeOut, holdEnd, mode, weightCurve, mask)
        {
        }
    }
}
