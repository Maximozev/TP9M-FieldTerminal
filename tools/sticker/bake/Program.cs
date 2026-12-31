// Puts a new sticker onto the pictures of a PDA, for its model in the inventory. The one in the hands gets it from the mod itself, with the wear of that PDA.
// dotnet run --project tools/sticker/bake -- <repo> <out>     writes <out>/pda and <out>/rugged, for make_item_bundle.py --model
using System.IO.Compression; using FieldTerminal.Core;
foreach ((string unit, string folder, string name, PdaUnit kind) in new[] { ("pda", "build", "T_PDA", PdaUnit.FieldPda), ("rugged", "build_rugged", "T_Rugged", PdaUnit.RuggedTablet) })
{
    string from = Path.Combine(args[0], "assets", "model", folder), to = Path.Combine(args[1], unit), assets = Path.Combine(args[0], "assets", "damage");
    Directory.CreateDirectory(to);
    (byte[] Head, byte[] Data) Read(string f) { byte[] all = File.ReadAllBytes(Path.Combine(from, f)); var data = new byte[BitConverter.ToInt32(all, 12)]; using var u = new DeflateStream(new MemoryStream(all, 16, all.Length - 16), CompressionMode.Decompress); u.ReadExactly(data); return (all[..16], data); }
    void Write(string f, (byte[] Head, byte[] Data) p) { using var file = File.Create(Path.Combine(to, f)); file.Write(p.Head); using var z = new DeflateStream(file, CompressionLevel.SmallestSize); z.Write(p.Data); }
    var (picture, relief, gloss) = (Read(name + "_DiffuseSpec.tex"), Read(name + "_NormalPacked.tex"), Read(name + "_Gloss.tex"));
    using var damage = File.OpenRead(Path.Combine(assets, $"case_{unit}.bin")); using var sticker = File.OpenRead(Path.Combine(assets, "sticker.bin"));
    new CaseDamage(damage).Stick(new CaseSticker(sticker), CaseSticker.On(kind)!.Value, picture.Data, relief.Data, false, gloss.Data, new(System.Numerics.Vector3.One, false, 0, 0));
    Write(name + "_DiffuseSpec.tex", picture); Write(name + "_NormalPacked.tex", relief); Write(name + "_Gloss.tex", gloss);
    foreach (string f in new[] { "layout.json", unit + ".mesh" }) File.Copy(Path.Combine(from, f), Path.Combine(to, f), true);
}
