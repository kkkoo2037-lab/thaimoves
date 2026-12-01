using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Xml;
using System.Xml.Linq;

static class TuneHandling
{
    static HashSet<string> TargetAi = new HashSet<string> { "SPORTS_CAR" };
    static HashSet<string> ExtraNames = new HashSet<string>();

    static readonly Dictionary<string, (double mul, double lo, double hi)> Mult =
        new Dictionary<string, (double, double, double)>
    {
        ["fInitialDriveForce"]        = (1.35, 0.10, 0.60),
        ["fInitialDriveMaxFlatVel"]   = (1.10, 80.0, 260.0),
        ["fTractionCurveMax"]         = (1.15, 1.0, 3.2),
        ["fTractionCurveMin"]         = (1.15, 0.8, 3.0),
        ["fLowSpeedTractionLossMult"] = (0.50, 0.0, 2.0),
        ["fTractionLossMult"]         = (0.75, 0.2, 2.0),
        ["fBrakeForce"]               = (1.40, 0.3, 2.2),
        ["fSteeringLock"]             = (1.10, 25.0, 50.0),
        ["fAntiRollBarForce"]         = (1.30, 0.0, 1.5),
    };
    static readonly Dictionary<string, double> SetMin = new Dictionary<string, double>
    {
        ["fDriveInertia"] = 1.0,
    };
    static readonly Dictionary<string, double> SetValue = new Dictionary<string, double>
    {
        ["fClutchChangeRateScaleUpShift"] = 3.0,
        ["fClutchChangeRateScaleDownShift"] = 3.0,
    };
    const double ComZMax = -0.15;

    static readonly HashSet<string> SkipTypes = new HashSet<string>
    {
        "CBikeHandlingData", "CFlyingHandlingData", "CBoatHandlingData",
        "CSeaPlaneHandlingData", "CSubmarineHandlingData",
    };
    const string OutDir = "handling_tuned";

    static string Fmt(double v) => v.ToString("F6", CultureInfo.InvariantCulture);
    static double Num(string s) => double.Parse(s, CultureInfo.InvariantCulture);

    static bool Wanted(XElement item)
    {
        if (item.Descendants("Item").Any(x => SkipTypes.Contains((string)x.Attribute("type") ?? "")))
            return false;
        string name = ((string)item.Element("handlingName") ?? "").Trim().ToUpperInvariant();
        if (ExtraNames.Contains(name)) return true;
        string ai = ((string)item.Element("AIHandling") ?? "").Trim().ToUpperInvariant();
        return TargetAi.Contains(ai);
    }

    static void Tune(XElement item)
    {
        foreach (var kv in Mult)
        {
            var a = item.Element(kv.Key)?.Attribute("value");
            if (a == null) continue;
            double v = Num(a.Value) * kv.Value.mul;
            a.Value = Fmt(Math.Min(Math.Max(v, kv.Value.lo), kv.Value.hi));
        }
        foreach (var kv in SetMin)
        {
            var a = item.Element(kv.Key)?.Attribute("value");
            if (a != null) a.Value = Fmt(Math.Max(Num(a.Value), kv.Value));
        }
        foreach (var kv in SetValue)
        {
            var a = item.Element(kv.Key)?.Attribute("value");
            if (a != null) a.Value = Fmt(kv.Value);
        }
        var z = item.Element("vecCentreOfMassOffset")?.Attribute("z");
        if (z != null) z.Value = Fmt(Math.Min(Num(z.Value), ComZMax));
    }

    static void Process(string path, string rootDir)
    {
        XDocument doc;
        try { doc = XDocument.Load(path); }
        catch (XmlException e) { Console.WriteLine($"skip {path}: {e.Message}"); return; }

        int done = 0, kept = 0;
        foreach (var item in doc.Descendants("Item").Where(x => (string)x.Attribute("type") == "CHandlingData"))
        {
            if (Wanted(item)) { Tune(item); done++; } else kept++;
        }

        string rel = Path.GetRelativePath(rootDir, path);
        if (rel.StartsWith("..")) rel = Path.Combine(Path.GetFileName(Path.GetDirectoryName(Path.GetFullPath(path))) ?? "", Path.GetFileName(path));
        string dest = Path.Combine(OutDir, rel);
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(dest)));
        doc.Save(dest);
        Console.WriteLine($"{path}: tuned {done}, untouched {kept}");
    }

    static bool IsIgnored(string path)
    {
        var parts = path.Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        return parts.Contains(OutDir) || parts.Contains("bin") || parts.Contains("obj") || parts.Contains(".git");
    }

    static HashSet<string> ParseList(string s) =>
        new HashSet<string>(s.Split(',').Select(x => x.Trim().ToUpperInvariant()).Where(x => x.Length > 0));

    static void Main(string[] args)
    {
        var paths = new List<string>();
        foreach (var a in args)
        {
            if (a.StartsWith("--ai=")) TargetAi = ParseList(a.Substring(5));
            else if (a.StartsWith("--include=")) ExtraNames = ParseList(a.Substring(10));
            else paths.Add(a);
        }
        if (paths.Count == 0) paths.Add(".");

        foreach (var p in paths)
        {
            if (File.Exists(p)) Process(p, Path.GetDirectoryName(Path.GetFullPath(p)));
            else
                foreach (var f in Directory.EnumerateFiles(p, "handling.meta", SearchOption.AllDirectories))
                    if (!IsIgnored(f)) Process(f, p);
        }
        Console.WriteLine("done -> handling_tuned/");
    }
}
