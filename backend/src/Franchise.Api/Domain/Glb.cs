using System.Buffers.Binary;
using System.Text;
using System.Text.Json;

namespace Franchise.Api.Domain;

/// <summary>Checks a binary glTF (.glb) 3D model and reads its size, without a 3D library.</summary>
public static class Glb
{
    public const int MaxBytes = 15 * 1024 * 1024;

    public record Info(double? SizeCm, int Meshes, IReadOnlyList<string> Warnings);

    /// <summary>Null and an error when the bytes aren't a usable glTF 2.0 binary.</summary>
    public static (Info? Info, string? Error) Read(ReadOnlySpan<byte> bytes)
    {
        if (bytes.Length < 20) return (null, "That file is empty or too small to be a 3D model.");
        if (bytes.Length > MaxBytes) return (null, $"Keep the model under {MaxBytes / 1024 / 1024} MB so it opens quickly on phones.");
        if (!bytes[..4].SequenceEqual("glTF"u8)) return (null, "Upload a .glb file (binary glTF). Most 3D scanning apps can export one.");
        if (BinaryPrimitives.ReadUInt32LittleEndian(bytes[4..]) != 2) return (null, "Only glTF version 2 models work in phone AR.");
        var length = BinaryPrimitives.ReadUInt32LittleEndian(bytes[8..]);
        if (length != bytes.Length) return (null, "The file looks cut short. Export it again.");
        var jsonLength = (int)BinaryPrimitives.ReadUInt32LittleEndian(bytes[12..]);
        if (BinaryPrimitives.ReadUInt32LittleEndian(bytes[16..]) != 0x4E4F534A || 20 + jsonLength > bytes.Length) return (null, "The file's description part is missing.");
        JsonDocument doc;
        try { doc = JsonDocument.Parse(Encoding.UTF8.GetString(bytes.Slice(20, jsonLength))); }
        catch (JsonException) { return (null, "The file's description part can't be read."); }

        using (doc)
        {
            var root = doc.RootElement;
            var warnings = new List<string>();
            if (root.TryGetProperty("extensionsRequired", out var req) && req.GetArrayLength() > 0)
                warnings.Add($"Needs {string.Join(", ", req.EnumerateArray().Select(x => x.GetString()))}; some phones may not show it.");
            var meshes = root.TryGetProperty("meshes", out var m) ? m.GetArrayLength() : 0;
            if (meshes == 0) return (null, "The model has no shapes in it.");
            // The size from the corners of every shape's points (each glTF file must give them), in metres.
            double[] min = [double.MaxValue, double.MaxValue, double.MaxValue], max = [double.MinValue, double.MinValue, double.MinValue];
            var accessors = root.TryGetProperty("accessors", out var a) ? a : default;
            foreach (var mesh in m.EnumerateArray())
                foreach (var prim in mesh.GetProperty("primitives").EnumerateArray())
                    if (prim.TryGetProperty("attributes", out var attrs) && attrs.TryGetProperty("POSITION", out var pos) && accessors.ValueKind == JsonValueKind.Array)
                    {
                        var acc = accessors[pos.GetInt32()];
                        if (!acc.TryGetProperty("min", out var lo) || !acc.TryGetProperty("max", out var hi)) continue;
                        for (var i = 0; i < 3; i++) { min[i] = Math.Min(min[i], lo[i].GetDouble()); max[i] = Math.Max(max[i], hi[i].GetDouble()); }
                    }
            double? size = min[0] == double.MaxValue ? null : Math.Round(Enumerable.Range(0, 3).Max(i => max[i] - min[i]) * 100, 1);
            if (size is null) warnings.Add("Couldn't read the model's size.");
            else if (size < 5) warnings.Add($"The dish is only {size} cm across. It may have been exported in the wrong units; it should be in metres.");
            else if (size > 80) warnings.Add($"The dish is {size} cm across, bigger than a plate. Check that it was exported in metres.");
            if (bytes.Length > 8 * 1024 * 1024) warnings.Add("Over 8 MB: it will be slow to open on mobile data.");
            return (new Info(size, meshes, warnings), null);
        }
    }
}
