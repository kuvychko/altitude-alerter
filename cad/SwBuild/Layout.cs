namespace SwBuild;

/// <summary>
/// Derived positions in the assembly frame (mm): origin at the centre of the TFT active area on
/// the front face, X right, Y up, Z into the case (front face Z=0, lid inner face Z=InteriorDepth).
/// Everything that more than one part needs to agree on is computed here, once.
/// </summary>
sealed class Layout
{
    public readonly Params P;
    public readonly double Wall;

    // Case
    public readonly double HalfW, HalfH, Depth;        // outer
    public readonly double InHalfW, InHalfH;           // inner wall faces
    public readonly double LidInZ, LidOutZ;

    // TFT
    public readonly double PcbLeft, PcbRight, PcbBottom, PcbTop;
    public readonly double GlassLeft, GlassRight, GlassBottom, GlassTop;
    public readonly (double X, double Y)[] TftHoles;
    public readonly double WinHalfW, WinHalfH;
    public readonly double TftPcbFrontZ;               // glass-side surface of the TFT PCB

    // Encoders
    public readonly double KnobX;                      // ± knob/encoder axis
    public readonly double PocketInW, PocketInH, PocketOutW, PocketOutH;

    // Lid screws / corner bosses
    public readonly (double X, double Y)[] CornerBosses;
    // M3 insert positions in the lid for a mounting bracket.
    public readonly (double X, double Y)[] MountHoles;

    // Piezo transducer centre X (board hangs on its centre hole; transducer sits toward its left end)
    public readonly double TransducerX;

    // RP2040
    public readonly double RpLeft, RpRight, RpBottom, RpTop, UsbZ0, UsbZ1, UsbBackY;
    public readonly (double X, double Y) Boot;

    public Layout(Params p)
    {
        P = p;
        var c = p.Case; var t = p.Tft; var e = p.Encoder; var k = p.Knob;
        Wall = p.Print.Wall;

        // TFT placement: active area centred on the origin, assumed offset from the flex (left) side.
        double aaLeft = -t.AaW / 2;
        GlassLeft = aaLeft - t.AaFromGlassLeft;
        GlassRight = GlassLeft + t.GlassW;
        GlassBottom = -t.GlassH / 2;
        GlassTop = GlassBottom + t.GlassH;
        PcbLeft = GlassLeft - t.GlassX;
        PcbRight = PcbLeft + t.PcbW;
        PcbBottom = GlassBottom - t.GlassY;
        PcbTop = PcbBottom + t.PcbH;
        TftHoles =
        [
            (PcbLeft + t.HoleInset, PcbBottom + t.HoleInset), (PcbRight - t.HoleInset, PcbBottom + t.HoleInset),
            (PcbLeft + t.HoleInset, PcbTop - t.HoleInset), (PcbRight - t.HoleInset, PcbTop - t.HoleInset),
        ];
        WinHalfW = t.AaW / 2 + c.WindowMargin;
        WinHalfH = t.AaH / 2 + c.WindowMargin;
        TftPcbFrontZ = Wall + t.GlassT + c.TftStandoffExtra;

        // Knobs flank the active area.
        KnobX = t.AaW / 2 + c.KnobToActiveEdge;
        double cl = e.PocketClearance;
        PocketInW = e.BodyW + 2 * cl; PocketInH = e.BodyH + 2 * cl;
        PocketOutW = PocketInW + 2 * p.Coupon.PocketWall; PocketOutH = PocketInH + 2 * p.Coupon.PocketWall;

        // Case envelope.
        HalfW = KnobX + k.Od / 2 + c.KnobSideMargin;
        InHalfW = HalfW - Wall;
        InHalfH = Math.Max(PcbTop, -PcbBottom) + c.TftClearance;
        HalfH = InHalfH + Wall;
        LidInZ = c.InteriorDepth;
        LidOutZ = LidInZ + p.Lid.Thickness;
        Depth = LidOutZ;

        // Corner bosses sit on the centre of the inner corner radius so they merge with the walls.
        double innerR = c.CornerR - Wall;
        double bx = InHalfW - innerR, by = InHalfH - innerR;
        CornerBosses = [(-bx, -by), (bx, -by), (-bx, by), (bx, by)];
        var lp = p.Lid;
        MountHoles = [(-lp.MountX, -lp.MountY), (lp.MountX, -lp.MountY), (-lp.MountX, lp.MountY), (lp.MountX, lp.MountY)];

        // RP2040: left of centre to leave the right half for the sensor bay. The USB-C receptacle's
        // face is flush with the outer bottom surface, so the board edge reaches into the bottom wall.
        var r = p.Rp2040;
        RpLeft = r.CenterX - r.W / 2; RpRight = r.CenterX + r.W / 2;
        RpBottom = -HalfH + r.UsbOverhang - r.UsbProud; RpTop = RpBottom + r.H;
        UsbZ0 = r.PcbBackZ + r.UsbTop - r.UsbShellH; UsbZ1 = r.PcbBackZ + r.UsbTop;
        UsbBackY = RpBottom - r.UsbOverhang + r.UsbLength;
        // Component side faces the lid (+Z), so seen from the back X is mirrored: board-left is model +X.
        Boot = (RpRight - r.BootX, RpBottom + r.BootY);

        var pz = p.Piezo;
        TransducerX = pz.CenterX - (pz.HoleX - pz.TransFromEdge);

        Check();
    }

    void Check()
    {
        var c = P.Case;
        Require(PcbLeft > -(KnobX - PocketOutW / 2), $"TFT PCB ({PcbLeft:0.##}) collides with left encoder pocket ({-(KnobX - PocketOutW / 2):0.##})");
        Require(PcbRight < KnobX - PocketOutW / 2, "TFT PCB collides with right encoder pocket");
        foreach (var (x, _) in TftHoles)
        {
            double r = c.TftStandoffD / 2;
            Require(x + r < GlassLeft || x - r > GlassRight, $"TFT standoff at x={x:0.##} overlaps the glass");
        }
        Require(KnobX + PocketOutW / 2 < InHalfW, "encoder pocket hits the side wall");
        var s = P.Sensors;
        Require(RpRight + 0.5 < s.BayX0, "RP2040 overlaps the sensor bay");
        var m3 = P.Inserts.M3;
        Require(m3.Length + 1.0 <= P.Lid.Thickness + P.Lid.MountBossLen - 0.6, "mount insert hole leaves less than 0.6 mm at the boss tip");
        Require(P.Lid.MountX - m3.BossOd / 2 > s.BayX1 + 1.0, "mount boss too close to the sensor bay");
        foreach (var (cx, cy) in CornerBosses)
            Require(double.Hypot(Math.Abs(cx) - P.Lid.MountX, Math.Abs(cy) - P.Lid.MountY) > m3.BossOd + 1.0, "mount boss too close to a corner boss");
        var rp = P.Rp2040;
        Require(RpBottom - rp.EdgeSlotClearance - (-HalfH) >= 0.6, "RP2040 edge slot leaves less than 0.6 mm of bottom wall");
        Require(RpBottom < -InHalfH, "RP2040 edge does not reach the wall slot");
        Require(rp.FingerGap + rp.FingerT <= rp.UsbBackClear - 0.2, "USB finger does not fit in the clear strip behind the receptacle");
        Require(s.BayX1 < KnobX - P.Encoder.BodyW / 2 - 1.0, "sensor bay too close to the right encoder");
        Require(s.BayX0 + s.BayWall + s.Bmp581Gap + s.Bmp581.W <= s.BayX1 - s.BayWall - 0.2, "BMP581 (shifted for its plug) does not fit in the sensor bay");
        Require(s.Bmp581Gap >= s.PlugProtrusion + 3.0, "no room for the BMP581 cable to bend after the plug");
        Require(2 * (s.BayY - s.BayWall) >= s.Bmp581.H + s.Bmp280.H + 1.0, "BMP581 + BMP280 do not fit in the bay height");
        var pz = P.Piezo;
        Require(pz.HoleX - pz.TransFromEdge - pz.TransD / 2 - pz.BossD / 2 >= 0.4, "piezo boss too close to the transducer");
        Require(pz.SpigotD <= pz.HoleD - 0.2 && pz.SpigotD >= P.Inserts.M2.Hole + 1.0, "piezo spigot must clear the board hole and keep a wall round the M2 insert");
        Require(pz.SpigotH < pz.PcbT, "piezo spigot must be shorter than the PCB so the screw clamps");
        Require(s.BayY < InHalfH - P.Lid.LipClearance - P.Lid.LipWidth, "sensor bay hits the lid lip");
        foreach (var (x, y) in TftHoles)
            Require(Math.Abs(x) > WinHalfW + P.Case.M3CountersinkD / 2 || Math.Abs(y) > WinHalfH + P.Case.M3CountersinkD / 2,
                "TFT screw countersink intrudes into the window");
    }

    static void Require(bool ok, string why)
    {
        if (!ok) throw new InvalidDataException("layout: " + why);
    }

    public override string ToString() =>
        $"case {2 * HalfW:0.0} × {2 * HalfH:0.0} × {Depth:0.0} mm; knobs at x=±{KnobX:0.0}; " +
        $"TFT PCB x [{PcbLeft:0.0}, {PcbRight:0.0}] y [{PcbBottom:0.0}, {PcbTop:0.0}]; window {2 * WinHalfW:0.0} × {2 * WinHalfH:0.0}";
}
