using Ked.Animation.Authoring;
using Ked.Animation.Core;

var project = AnimationDocument.Load(File.ReadAllText(args.Single()));
var preview = project.Compile(preview: true);
var runtime = AnimationJson.Deserialize(AnimationJson.Serialize(project.Compile()));
var frame = runtime.Rig.CreateFrame();
var reference = preview.Rig.CreateFrame();
for (int i = 0; i <= 72; i++)
{
    double t = project.Seconds(i);
    runtime.Evaluate(t, frame);
    preview.Evaluate(t, reference);
    foreach (var pair in reference.Pose)
        if (!pair.Value.Equals(frame.Pose[pair.Key]))
            throw new InvalidOperationException($"Frame {i} differs on {pair.Key}.");
}

runtime.Evaluate(.12, frame);
float popup = frame.Pose[new("popup", "scale.x")].Number;
float cut = frame.Pose[new("cut", "scale.x")].Number;
if (Math.Abs(popup - 1.08) > .00001 || Math.Abs(cut - 1.88) > .00001)
    throw new InvalidOperationException("Independent placements failed.");

var events = new List<MarkerHit>();
runtime.CollectMarkers(0, 2, events);
if (!events.Select(e => e.Marker.Name).SequenceEqual(new[] { "covered", "release" }))
    throw new InvalidOperationException("Transition events differ.");

Console.WriteLine($"Packages verified. 73 frames, popup {popup}, cut-in {cut}, {events.Count} markers.");
