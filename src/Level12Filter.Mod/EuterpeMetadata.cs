using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Level12Filter;

internal sealed class ChartRating
{
    public string MapName { get; init; } = string.Empty;
    public float? Displayed { get; init; }
    public float? Predicted { get; init; }
}

internal sealed class ChartMetadata
{
    public int Cid { get; init; }
    public string Name { get; init; } = string.Empty;
    public string NameRomanized { get; init; } = string.Empty;
    public string Author { get; init; } = string.Empty;
    public string Source { get; init; } = string.Empty;
    public float? HiddenRatingOverride { get; init; }
    public List<ChartRating> Maps { get; init; } = new();
}

/// <summary>
/// Read-only index of the Euterpe data that the game exposes:
/// <list type="bullet">
///   <item>custom charts: Euterpe_Charts/{Online,Offline}/*/manifest.epk (MessagePack);</item>
///   <item>official ratings: Euterpe's roboko/vanilla rating table.</item>
/// </list>
/// Nothing is written back to Euterpe's files.
/// </summary>
internal sealed class EuterpeMetadata
{
    private static readonly Regex NumberPattern = new(@"-?\d+(?:\.\d+)?", RegexOptions.Compiled);

    private readonly Dictionary<int, List<ChartMetadata>> _byCid = new();
    private readonly Dictionary<string, ChartMetadata> _byNormalizedName = new(StringComparer.Ordinal);
    private readonly Dictionary<string, float[]> _officialRatings = new(StringComparer.Ordinal);

    public IReadOnlyDictionary<string, float[]> OfficialRatings => _officialRatings;
    public IReadOnlyDictionary<int, List<ChartMetadata>> ByCid => _byCid;
    public string RatingTablePath { get; private set; } = string.Empty;
    public int CustomChartCount { get; private set; }
    public int CustomFailedCount { get; private set; }

    public static EuterpeMetadata Load(string gameRoot, string userDataDirectory, Action<string>? log = null)
    {
        var metadata = new EuterpeMetadata();
        metadata.LoadCustomCharts(Path.Combine(gameRoot, "Euterpe_Charts"), log);
        metadata.LoadOfficialRatings(userDataDirectory, log);
        return metadata;
    }

    /// <summary>
    /// Cheap change detector for Euterpe's on-disk data: manifest paths, sizes and
    /// write times plus the possible official rating tables. The game can download
    /// charts while it is running, so the filter must notice new files without a restart.
    /// </summary>
    public static string ComputeContentSignature(string gameRoot, string userDataDirectory)
    {
        var builder = new StringBuilder(8192);
        foreach (var kind in new[] { "Online", "Offline" })
        {
            var kindRoot = Path.Combine(gameRoot, "Euterpe_Charts", kind);
            if (!Directory.Exists(kindRoot))
            {
                builder.Append("missing:").Append(kind).Append('\n');
                continue;
            }

            List<string> manifests;
            try
            {
                manifests = Directory.EnumerateFiles(kindRoot, "manifest.epk", SearchOption.AllDirectories).ToList();
            }
            catch (Exception ex)
            {
                builder.Append("error:").Append(kind).Append(':').Append(ex.Message).Append('\n');
                continue;
            }

            manifests.Sort(StringComparer.Ordinal);
            foreach (var path in manifests)
            {
                try
                {
                    var info = new FileInfo(path);
                    if (!info.Exists) continue;
                    builder.Append(path).Append('|').Append(info.Length).Append('|')
                        .Append(info.LastWriteTimeUtc.Ticks).Append('\n');
                }
                catch
                {
                    // A file can disappear while Euterpe rewrites the library; next scan sees the result.
                }
            }
        }

        foreach (var candidate in GetOfficialRatingCandidates(userDataDirectory))
        {
            try
            {
                var info = new FileInfo(candidate);
                if (!info.Exists) continue;
                builder.Append(candidate).Append('|').Append(info.Length).Append('|')
                    .Append(info.LastWriteTimeUtc.Ticks).Append('\n');
            }
            catch
            {
                // Ignore an unreadable candidate; the loader will do the same.
            }
        }

        return builder.ToString();
    }

    public ChartMetadata? FindCustomChart(string? uid, string? displayName)
    {
        if (string.IsNullOrWhiteSpace(uid)) return null;

        var dash = uid.LastIndexOf('-');
        if (dash >= 0 && dash + 1 < uid.Length &&
            int.TryParse(uid[(dash + 1)..], NumberStyles.Integer, CultureInfo.InvariantCulture, out var cid) &&
            _byCid.TryGetValue(cid, out var candidates))
        {
            foreach (var candidate in candidates)
            {
                if (NamesMatch(candidate, displayName)) return candidate;
            }
        }

        var normalized = NormalizeName(displayName);
        if (normalized.Length > 0 && _byNormalizedName.TryGetValue(normalized, out var byName))
        {
            return byName;
        }

        return null;
    }

    public bool HasOfficialRating(string uid) => _officialRatings.ContainsKey(uid);

    public bool HasOfficialLevel12(string uid)
    {
        if (!_officialRatings.TryGetValue(uid, out var ratings)) return false;
        foreach (var rating in ratings)
        {
            if (IsLevel12(rating)) return true;
        }
        return false;
    }

    /// <summary>True for 12.0 through 12.999... (the "Lv.12" bucket), not 11.9 and not 13.0.</summary>
    public static bool IsLevel12(float value)
    {
        return value >= 12f - 0.0001f && value < 13f - 0.0001f;
    }

    /// <summary>
    /// Euterpe's UI shows ratings with one decimal place. Its native fixed-precision
    /// formatting rounds ties to even, so 11.96 and 11.99 display as 12.0 while
    /// 12.96 displays as 13.0. Round predicted ratings the same way before deciding
    /// whether their displayed value is in the Lv.12 bucket.
    /// </summary>
    public static bool IsPredictedLevel12(float value)
    {
        var displayed = value.ToString("0.0", CultureInfo.InvariantCulture);
        return float.TryParse(displayed, NumberStyles.Float, CultureInfo.InvariantCulture, out var rounded)
            ? IsLevel12(rounded)
            : IsLevel12(value);
    }

    public static bool TryNumber(object? value, out float number)
    {
        number = 0f;
        switch (value)
        {
            case null:
                return false;
            case string text:
                var match = NumberPattern.Match(text);
                return match.Success && float.TryParse(match.Value, NumberStyles.Float, CultureInfo.InvariantCulture, out number);
            case long l:
                number = l;
                return true;
            case int i:
                number = i;
                return true;
            case float f:
                number = f;
                return true;
            case double d:
                number = (float)d;
                return true;
            default:
                return false;
        }
    }

    private static bool HasLevel12(ChartMetadata chart)
    {
        if (chart.HiddenRatingOverride is { } hidden && IsLevel12(hidden)) return true;
        foreach (var map in chart.Maps)
        {
            if (map.Displayed is { } displayed && IsLevel12(displayed)) return true;
            if (map.Predicted is { } predicted && IsPredictedLevel12(predicted)) return true;
        }
        return false;
    }

    public bool CustomHasLevel12(ChartMetadata chart) => HasLevel12(chart);

    private void LoadCustomCharts(string chartsRoot, Action<string>? log)
    {
        if (!Directory.Exists(chartsRoot))
        {
            log?.Invoke("Euterpe chart directory not found: " + chartsRoot);
            return;
        }

        var loaded = 0;
        var failed = 0;
        foreach (var kind in new[] { "Online", "Offline" })
        {
            var kindRoot = Path.Combine(chartsRoot, kind);
            if (!Directory.Exists(kindRoot)) continue;

            IEnumerable<string> manifests;
            try
            {
                manifests = Directory.EnumerateFiles(kindRoot, "manifest.epk", SearchOption.AllDirectories);
            }
            catch (Exception ex)
            {
                log?.Invoke($"cannot enumerate {kind}: {ex.Message}");
                continue;
            }

            foreach (var manifestPath in manifests)
            {
                try
                {
                    var chart = ParseManifest(manifestPath, kind);
                    if (chart == null) { failed++; continue; }
                    RegisterChart(chart);
                    loaded++;
                }
                catch (Exception ex)
                {
                    failed++;
                    log?.Invoke($"manifest parse failed ({Path.GetFileName(manifestPath)}): {ex.Message}");
                }
            }
        }

        CustomChartCount = loaded;
        CustomFailedCount = failed;
        log?.Invoke($"Euterpe custom charts: loaded={loaded} failed={failed} names={_byNormalizedName.Count}");
    }

    private void RegisterChart(ChartMetadata chart)
    {
        if (!_byCid.TryGetValue(chart.Cid, out var list))
        {
            list = new List<ChartMetadata>();
            _byCid[chart.Cid] = list;
        }
        list.Add(chart);

        AddName(chart.Name, chart);
        AddName(chart.NameRomanized, chart);
    }

    private void AddName(string? name, ChartMetadata chart)
    {
        var normalized = NormalizeName(name);
        if (normalized.Length > 0 && !_byNormalizedName.ContainsKey(normalized))
        {
            _byNormalizedName[normalized] = chart;
        }
    }

    private static ChartMetadata? ParseManifest(string path, string kind)
    {
        var document = MiniMessagePack.Decode(File.ReadAllBytes(path)) as Dictionary<string, object?>;
        if (document == null) return null;

        var cid = -1;
        if (document.TryGetValue("cid", out var cidValue) && TryNumber(cidValue, out var cidNumber))
        {
            cid = (int)cidNumber;
        }
        if (cid < 0)
        {
            var folder = Path.GetFileName(Path.GetDirectoryName(path));
            if (!int.TryParse(folder, out cid)) return null;
        }

        var meta = document.TryGetValue("meta", out var metaValue)
            ? metaValue as Dictionary<string, object?>
            : null;
        if (meta == null) return null;

        float? hiddenRatingOverride = null;
        if (meta.TryGetValue("hide_rating_override", out var hiddenRatingValue) &&
            TryNumber(hiddenRatingValue, out var hiddenRatingNumber))
        {
            hiddenRatingOverride = hiddenRatingNumber;
        }

        var chart = new ChartMetadata
        {
            Cid = cid,
            Name = meta.TryGetValue("name", out var name) && name is string nameText ? nameText : string.Empty,
            NameRomanized = meta.TryGetValue("name_romanized", out var romanized) && romanized is string romanizedText ? romanizedText : string.Empty,
            Author = meta.TryGetValue("author", out var author) && author is string authorText ? authorText : string.Empty,
            Source = kind,
            HiddenRatingOverride = hiddenRatingOverride,
        };

        if (meta.TryGetValue("maps", out var mapsValue) && mapsValue is Dictionary<string, object?> maps)
        {
            foreach (var (mapName, mapValue) in maps)
            {
                if (mapValue is not Dictionary<string, object?> map) continue;

                float? displayed = null;
                float? predicted = null;
                if (map.TryGetValue("rating", out var ratingValue) && TryNumber(ratingValue, out var ratingNumber))
                {
                    displayed = ratingNumber;
                }
                if (map.TryGetValue("predicted_rating", out var predictedValue) && TryNumber(predictedValue, out var predictedNumber))
                {
                    predicted = predictedNumber;
                }

                chart.Maps.Add(new ChartRating
                {
                    MapName = mapName,
                    Displayed = displayed,
                    Predicted = predicted,
                });
            }
        }

        return chart;
    }

    private static string[] GetOfficialRatingCandidates(string userDataDirectory)
    {
        var euteree = Path.Combine(userDataDirectory, "Euterpe");
        return new[]
        {
            Path.Combine(euteree, "roboko-table.json"),
            Path.Combine(euteree, "vanilla-table.json"),
            Path.Combine(euteree, "cache", "roboko-table.json"),
            Path.Combine(euteree, "cache", "vanilla-table.json"),
        };
    }

    private void LoadOfficialRatings(string userDataDirectory, Action<string>? log)
    {
        var candidates = GetOfficialRatingCandidates(userDataDirectory);

        string? best = null;
        DateTime bestTime = DateTime.MinValue;
        foreach (var candidate in candidates)
        {
            try
            {
                if (!File.Exists(candidate)) continue;
                var time = File.GetLastWriteTimeUtc(candidate);
                if (time > bestTime)
                {
                    best = candidate;
                    bestTime = time;
                }
            }
            catch { /* ignore one unreadable candidate */ }
        }

        if (best == null)
        {
            log?.Invoke("Euterpe rating table not found; only native level 12 will qualify");
            return;
        }

        RatingTablePath = best;
        try
        {
            using var document = JsonDocument.Parse(File.ReadAllText(best));
            if (!document.RootElement.TryGetProperty("constants", out var constants) ||
                constants.ValueKind != JsonValueKind.Object)
            {
                log?.Invoke("rating table has no constants object: " + best);
                return;
            }

            var songCount = 0;
            foreach (var song in constants.EnumerateObject())
            {
                if (song.Value.ValueKind != JsonValueKind.Array) continue;

                var values = new List<float>();
                foreach (var item in song.Value.EnumerateArray())
                {
                    if (item.ValueKind == JsonValueKind.Number && item.TryGetSingle(out var single))
                    {
                        values.Add(single);
                    }
                    else if (item.ValueKind == JsonValueKind.String &&
                             TryNumber(item.GetString(), out var parsed))
                    {
                        values.Add(parsed);
                    }
                    else
                    {
                        values.Add(0f);
                    }
                }

                if (values.Count > 0)
                {
                    _officialRatings[song.Name] = values.ToArray();
                    songCount++;
                }
            }

            var stamp = document.RootElement.TryGetProperty("stamp", out var stampValue)
                ? stampValue.ToString()
                : "?";
            log?.Invoke($"official rating table: {Path.GetFileName(best)} songs={songCount} stamp={stamp}");
        }
        catch (Exception ex)
        {
            log?.Invoke("official rating table load failed: " + ex.Message);
        }
    }

    private static bool NamesMatch(ChartMetadata chart, string? displayName)
    {
        var target = NormalizeName(displayName);
        if (target.Length == 0) return false;
        if (NormalizeName(chart.Name) == target) return true;
        if (NormalizeName(chart.NameRomanized) == target) return true;
        return false;
    }

    private static string NormalizeName(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return string.Empty;
        string normalized;
        try
        {
            normalized = value.Normalize(NormalizationForm.FormKC);
        }
        catch
        {
            normalized = value;
        }

        var builder = new StringBuilder(normalized.Length);
        foreach (var ch in normalized)
        {
            if (char.IsWhiteSpace(ch)) continue;
            builder.Append(char.ToLowerInvariant(ch));
        }
        return builder.ToString();
    }
}

/// <summary>Small MessagePack reader covering the manifest.epk value types.</summary>
internal sealed class MiniMessagePack
{
    private readonly byte[] _data;
    private int _pos;

    private MiniMessagePack(byte[] data)
    {
        _data = data;
    }

    public static object? Decode(byte[] data)
    {
        var reader = new MiniMessagePack(data);
        return reader.ReadValue();
    }

    private object? ReadValue()
    {
        var marker = ReadByte();
        if (marker <= 0x7f) return (long)marker;
        if (marker >= 0xe0) return (long)(sbyte)marker;
        if (marker is >= 0x80 and <= 0x8f) return ReadMap(marker & 0x0f);
        if (marker is >= 0x90 and <= 0x9f) return ReadArray(marker & 0x0f);
        if (marker is >= 0xa0 and <= 0xbf) return ReadString(marker & 0x1f);
        if (marker is >= 0xd4 and <= 0xd8)
        {
            var size = 1 << (marker - 0xd4);
            ReadByte(); // extension type
            ReadBytes(size);
            return null;
        }

        switch (marker)
        {
            case 0xc0: return null;
            case 0xc2: return false;
            case 0xc3: return true;
            case 0xc4: return ReadBytes(ReadByte());
            case 0xc5: return ReadBytes(ReadU16());
            case 0xc6: return ReadBytes(ReadI32());
            case 0xc7:
            {
                var size = ReadByte();
                ReadByte();
                return ReadBytes(size);
            }
            case 0xc8:
            {
                var size = ReadU16();
                ReadByte();
                return ReadBytes(size);
            }
            case 0xc9:
            {
                var size = ReadI32();
                ReadByte();
                return ReadBytes(size);
            }
            case 0xca: return (double)ReadSingle();
            case 0xcb: return ReadDouble();
            case 0xcc: return (long)ReadByte();
            case 0xcd: return (long)ReadU16();
            case 0xce: return (long)ReadU32();
            case 0xcf: return (long)ReadU64();
            case 0xd0: return (long)(sbyte)ReadByte();
            case 0xd1: return (long)ReadI16();
            case 0xd2: return (long)ReadI32();
            case 0xd3: return ReadI64();
            case 0xd9: return ReadString(ReadByte());
            case 0xda: return ReadString(ReadU16());
            case 0xdb: return ReadString(ReadI32());
            case 0xdc: return ReadArray(ReadU16());
            case 0xdd: return ReadArray(ReadI32());
            case 0xde: return ReadMap(ReadU16());
            case 0xdf: return ReadMap(ReadI32());
            default: throw new InvalidDataException($"unsupported MessagePack marker 0x{marker:x2} at {_pos - 1}");
        }
    }

    private Dictionary<string, object?> ReadMap(int count)
    {
        var map = new Dictionary<string, object?>(count);
        for (var i = 0; i < count; i++)
        {
            var keyValue = ReadValue();
            var key = keyValue as string ?? keyValue?.ToString() ?? string.Empty;
            map[key] = ReadValue();
        }
        return map;
    }

    private List<object?> ReadArray(int count)
    {
        var list = new List<object?>(count);
        for (var i = 0; i < count; i++) list.Add(ReadValue());
        return list;
    }

    private string ReadString(int length)
    {
        return Encoding.UTF8.GetString(ReadBytes(length));
    }

    private byte ReadByte() => ReadBytes(1)[0];

    private byte[] ReadBytes(int count)
    {
        if (count < 0 || _pos + count > _data.Length) throw new EndOfStreamException();
        var bytes = new byte[count];
        Buffer.BlockCopy(_data, _pos, bytes, 0, count);
        _pos += count;
        return bytes;
    }

    private int ReadU16() => (ReadByte() << 8) | ReadByte();
    private int ReadI16() => (short)ReadU16();
    private int ReadU32()
    {
        var value = ((long)ReadByte() << 24) | ((long)ReadByte() << 16) | ((long)ReadByte() << 8) | ReadByte();
        return checked((int)value);
    }
    private long ReadU64() => ReadI64();
    private int ReadI32()
    {
        var value = ((long)ReadByte() << 24) | ((long)ReadByte() << 16) | ((long)ReadByte() << 8) | ReadByte();
        return unchecked((int)value);
    }
    private long ReadI64()
    {
        long value = 0;
        for (var i = 0; i < 8; i++) value = (value << 8) | ReadByte();
        return value;
    }
    private float ReadSingle()
    {
        var bytes = ReadBytes(4);
        if (BitConverter.IsLittleEndian) Array.Reverse(bytes);
        return BitConverter.ToSingle(bytes, 0);
    }
    private double ReadDouble()
    {
        var bytes = ReadBytes(8);
        if (BitConverter.IsLittleEndian) Array.Reverse(bytes);
        return BitConverter.ToDouble(bytes, 0);
    }
}
