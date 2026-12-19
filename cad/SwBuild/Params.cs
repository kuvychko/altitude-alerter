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
    double PanelThickness, double BushingHoleClearance, double PocketClearance);

public sealed record KnobP(double Od, double Height, double BoreDepth, double RecessD, double RecessDepth, double PanelGap);

public sealed record CouponP(
    double[] EncoderClearances, double[] M3HoleVariants, double[] M2HoleVariants,
    double PocketWall, double PocketHeight, double BossHeight, double HoleExtraDepth);

public sealed record TftP(
    double PcbW, double PcbH, double PcbT, double HoleD, double HoleInset,
    double GlassW, double GlassH, double GlassX, double GlassY, double GlassT,
    double AaW, double AaH, double AaFromGlassLeft, double BackComponents, double HeaderPinsBack);

public sealed record CaseP(
    double InteriorDepth, double CornerR, double FrontEdgeR, double KnobToActiveEdge, double KnobSideMargin,
    double TftClearance, double WindowMargin, double WindowChamfer, double TftStandoffD, double TftStandoffExtra,
    double M3ClearanceD, double M3CountersinkD);

public sealed record LidP(double Thickness, double LipHeight, double LipWidth, double LipClearance, double LipCornerSetback,
    double MountX, double MountY, double MountBossLen);

public sealed record Rp2040P(
    double W, double H, double T, double CenterX, double ButtonH, double BootX, double BootY, double PcbBackZ,
    double UsbW, double UsbTop, double UsbShellH, double UsbOverhang, double UsbLength, double UsbProud,
    double UsbClearance, double BackPartsH, double EdgeSlotClearance,
    double BootHoleD, double BootTubeOd, double BootTubeGap, double FingerW, double FingerT, double FingerLip, double FingerGap, double UsbBackPartsH, double UsbBackClear);

public sealed record PiezoP(
    double PcbW, double PcbD, double PcbT, double HoleX, double HoleD, double TransD, double TransH, double TransFromEdge,
    double CenterX, double CenterZ, double BossD, double SpigotD, double SpigotH, int GrilleSlots, double GrilleSlotW, double GrilleSlotL, double GrillePitch);

public sealed record BoardP(double W, double H, double T, double HoleInset, double ConnectorH = 0);

public sealed record SensorsP(
    BoardP Bmp581, BoardP Bmp280, double StandoffD,
    double BayX0, double BayX1, double BayY, double BayWall, double BayFrontZ,
    int VentSlots, double VentSlotW, double VentSlotL, double VentX, double VentPitch, double BaffleX, double BaffleH,
    double Bmp581Gap, double PlugProtrusion, double PlugH, double NotchY0, double NotchY1, double NotchDepth);

public sealed record Params(
    PrintP Print, InsertsP Inserts, EncoderP Encoder, KnobP Knob, CouponP Coupon,
    TftP Tft, CaseP Case, LidP Lid, Rp2040P Rp2040, PiezoP Piezo, SensorsP Sensors)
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
