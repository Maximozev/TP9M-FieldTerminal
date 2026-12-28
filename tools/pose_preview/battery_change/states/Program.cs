using FieldTerminal.Core; using System.Text.Json;
var all = new Dictionary<string, object>();
foreach (var (n, o, f) in new[] { ("green", BatteryShape.Cell, BatteryShape.Cell), ("aa", BatteryShape.Cells, BatteryShape.Cells), ("pack", BatteryShape.Pack, BatteryShape.Pack) }) {
  var c = new BatteryChange(); c.Start(o, f); var l = new List<object>();
  for (float t = 0; t <= c.Seconds + 0.001f; t += 0.02f) { var s = c.At(t); float[] P(BatteryPart b) => [b.Seen ? 1 : 0, b.X, b.Y, b.Z, b.Tilt, b.Held ? 1 : 0];
    l.Add(new { t, m = new[] { s.Slide, s.Work, s.X, s.Y, s.Z, s.Gap, s.Flat, s.Cover, s.Push, s.Far }, look = new[] { s.Look.X, s.Look.Y, s.Look.Z, s.Look.Pitch, s.Look.Yaw, s.Look.Roll, s.Look.HandAngle }, p = new[] { P(s.Old1), P(s.Old2), P(s.New1), P(s.New2) } }); }
  all[n] = new { seconds = c.Seconds, frames = l }; }
{ var c = new BatteryChange(); c.Look(); var l = new List<object>(); for (float t = 0; t < 7f; t += 0.02f) { var s = c.Now; l.Add(new { t, m = new[] { s.Slide, s.Work, s.X, s.Y, s.Z, s.Gap, s.Flat, s.Cover, s.Push, s.Far }, look = new[] { s.Look.X, s.Look.Y, s.Look.Z, s.Look.Pitch, s.Look.Yaw, s.Look.Roll, s.Look.HandAngle }, p = Array.Empty<float[]>() }); if (t > 5.2f && !c.IsEnding) c.End(1f); c.Step(0.02f); }
  all["look"] = new { seconds = 7f, frames = l }; }
File.WriteAllText(args[0], JsonSerializer.Serialize(all));
