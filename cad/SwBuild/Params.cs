using System.Text.Json;

namespace SwBuild;

// Mirrors cad/params.json. All values in mm.

public sealed record PrintP(double Clearance, double Wall);
public sealed record InsertP(double Od, double Length, double Hole, double BossOd);
public sealed record InsertsP(InsertP M3, InsertP M2);

public sealed record EncoderP(
    double BodyW, double BodyH, double BodyDepth, double PinLength,
    double BushingD, double BushingLength, double ShaftLength,
    double NutThickness, double WasherThickness, double WasherOd,
    double PanelThickness, double BushingHoleClearance);

public sealed record KnobP(double Od, double Height, double BoreDepth, double RecessD, double RecessDepth, double PanelGap);

public sealed record CouponP(
    double[] EncoderClearances, double[] M3HoleVariants, double[] M2HoleVariants,
    double PocketWall, double PocketHeight, double BossHeight, double HoleExtraDepth);

public sealed record Params(PrintP Print, InsertsP Inserts, EncoderP Encoder, KnobP Knob, CouponP Coupon)
{
    public static Params Load(string path)
    {
        var opts = new JsonSerializerOptions { PropertyNameCaseInsensitive = true, ReadCommentHandling = JsonCommentHandling.Skip };
        var p = JsonSerializer.Deserialize<Params>(File.ReadAllText(path), opts)
            ?? throw new InvalidDataException($"Could not read {path}.");
        p.Check();
        return p;
    }

    /// <summary>Design rules that must hold for the parts to assemble; fail early with the reason.</summary>
    void Check()
    {
        var e = Encoder; var k = Knob;
        double t = e.PanelThickness;
        double nutStack = e.NutThickness + e.WasherThickness;
        Require(t + nutStack <= e.BushingLength, $"panel {t} + nut/washer {nutStack} exceeds bushing {e.BushingLength}");
        double bushingAbove = e.BushingLength - t;
        double recessCeiling = k.PanelGap + k.RecessDepth;
        Require(bushingAbove <= recessCeiling - 0.2, $"bushing protrudes {bushingAbove:0.##} above panel; knob recess ceiling is at {recessCeiling:0.##}");
        double shaftInKnob = e.ShaftLength - t - k.PanelGap;
        Require(shaftInKnob <= k.BoreDepth, $"shaft enters knob {shaftInKnob:0.##} > bore {k.BoreDepth}");
        Require(e.WasherOd <= k.RecessD, "washer does not fit inside knob recess");
    }

    static void Require(bool ok, string why)
    {
        if (!ok) throw new InvalidDataException("params.json: " + why);
    }
}
