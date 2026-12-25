using System.Windows.Media;

namespace LumenDeck.Material;

internal enum CatPose { Watching, Bored, Reaching, Asleep }

/// <summary>
/// The room's cat, a golden British Shorthair. About 130 wide and 134 tall when
/// it sits, with its feet at (0, 0). It knows nothing about displays.
/// </summary>
internal static class Cat
{
    private static readonly Color Gold = Ink.Hex("#EDB978"), Light = Ink.Hex("#FADDB0"), Deep = Ink.Hex("#D59C61"),
        Tip = Ink.Hex("#997657"), Dark = Ink.Hex("#4A3530"), White = Ink.Hex("#FFF6E8"), Nose = Ink.Hex("#C96A5C"),
        Iris = Ink.Hex("#5FA99C"), IrisLight = Ink.Hex("#A6DCC8"), Ear = Ink.Hex("#EFB79C");

    private const string Skull = "M-39,2 C-41,-12 -38,-22 -31,-28 L-31.5,-37 Q-30,-42.5 -25,-40 L-16,-34 C-8,-36.5 8,-36.5 16,-34 L25,-40 Q30,-42.5 31.5,-37 L31,-28 C38,-22 41,-12 39,2 C38,18 25,29 0,29 C-25,29 -38,18 -39,2 Z";

    /// <param name="lookX">Where it looks, -1 to 1.</param><param name="lookY">-1 is up.</param>
    /// <param name="pupil">0 is a slit in bright light, 1 a full moon.</param>
    /// <param name="reach">0 to 1, how far the paw is out.</param>
    internal static void Draw(DrawingContext context, CatPose pose, double lookX = 0, double lookY = 0, double pupil = 0.6, double reach = 1)
    {
        var s = new Sketch(context);
        switch (pose)
        {
            case CatPose.Bored: Lying(s, lookX, pupil); break;
            case CatPose.Reaching: Playing(s, lookX, lookY, pupil, reach); break;
            case CatPose.Asleep: Curled(s); break;
            default: Sitting(s, lookX, lookY, pupil); break;
        }
    }

    private static void Sitting(Sketch s, double lx, double ly, double pupil)
    {
        Tail(s, "M34,-9 C62,-2 84,-14 78,-36", "M80,-25 C80,-30 79,-33 78,-36", "M60,-9 L63,1 M70,-14 L78,-7");
        // Short, wide and sturdy: the shoulders are nearly as broad as the hips.
        const string body = "M-42,0 C-52,-30 -42,-64 -18,-76 L18,-76 C46,-64 58,-28 48,0 Z";
        s.Fill(body, Gold);
        s.Clip(body);
        s.Coat("M62,4 C64,-34 52,-66 24,-84 L16,-84 C36,-58 40,-28 36,4 Z", Deep);
        s.Coat("M62,4 C64,-30 54,-62 32,-82 L30,-82 C47,-54 50,-26 49,4 Z", Tip, 7);
        s.Coat("M-62,4 C-64,-34 -50,-66 -24,-84 L-18,-84 C-38,-58 -47,-28 -45,4 Z", Deep, 7);
        s.Coat("M-19,-84 C-23,-62 -17,-47 -6,-42 C-3,-30 -3,-10 -4,4 L4,4 C3,-10 3,-30 6,-42 C17,-47 23,-62 19,-84 Z", White, 6);
        Ticks(s, "M27,-58 l4,5 M34,-48 l4,6 M39,-36 l3,6 M31,-34 l3,6 M36,-22 l2,6 M-36,-52 l-3,6 M-41,-38 l-2,6");
        s.Pop();
        s.Oval(-37, -4, 13, 6.5, Tip); s.Oval(41, -4, 14, 6.5, Tip); // hind feet, dark as if dipped
        Foreleg(s, -16, 1); Foreleg(s, 15, -1);
        s.Place(lx * 4, -94 + ly * 3, lx * 6);
        Head(s, lx, ly, pupil, 0); s.Pop();
    }
    private static void Foreleg(Sketch s, double x, int side)
    {
        s.Place(x, 0, 0, side);
        s.Fill("M-14,-66 C-14,-30 -12,-14 -12,-6 C-13,2 -7,3 0,3 C7,3 13,2 12,-6 C12,-14 13,-24 11,-32 C8,-44 -4,-52 -14,-66 Z", Gold);
        s.Fill("M-12,-9 C-13,2 -7,3 0,3 C7,3 13,2 12,-9 C6,-13 -6,-13 -12,-9 Z", Light);
        s.Line("M-11,-30 Q-4,-27 1,-29 M-11.4,-22 Q-4,-19 2,-21 M11,-26 Q7,-24 4,-25", Tip, 2.4);
        s.Line("M-4,3 L-4,-2 M4,3 L4,-2", Tip, 1.5);
        s.Pop();
    }

    private static void Lying(Sketch s, double lx, double pupil)
    {
        Tail(s, "M54,-8 C74,-3 92,2 100,-11", "M92,-3 C96,-4 99,-7 100,-11", "M70,-9 L71,2 M80,-6 L80,4");
        const string body = "M-52,0 C-60,-26 -40,-50 -8,-54 C30,-60 66,-46 68,-18 C69,-8 66,0 62,0 Z";
        s.Fill(body, Gold);
        s.Clip(body);
        s.Coat("M-30,-66 L70,-70 L84,4 L58,4 C62,-24 34,-41 -30,-49 Z", Deep);
        s.Coat("M-6,-70 L70,-74 L88,-4 L68,2 C66,-32 40,-50 -6,-57 Z", Tip);
        Ticks(s, "M8,-44 l5,5 M20,-43 l5,5 M32,-40 l5,6 M42,-33 l4,6 M15,-34 l4,6 M28,-31 l4,6 M50,-23 l3,6");
        s.Line("M36,0 C28,-10 32,-24 46,-26", Tip, 2.2);
        s.Pop();
        s.Oval(43, -4.5, 17, 7, Tip);
        // Both forelegs straight out in front, and the chin on top of them.
        s.Fill("M-74,1 C-84,1 -84,-14 -73,-14 L-22,-16 L-20,1 Z", Gold);
        s.Fill("M-68,1 L-74,1 C-84,1 -84,-14 -73,-14 L-68,-14 C-64,-9 -64,-4 -68,1 Z", Light);
        s.Line("M-56,-14 L-55,-7 M-49,-14.5 L-48,-7", Tip, 2.4);
        s.Place(-37 + lx * 2, -32, -4, 1, 0.97);
        Head(s, lx * 0.7, 0.35, pupil, 0.52); s.Pop();
    }

    private static void Playing(Sketch s, double lx, double ly, double pupil, double reach)
    {
        // On its back, all paws out, with the pale belly up and the dark soles showing.
        Tail(s, "M56,-9 C76,-4 92,-8 99,-20", "M95,-12.6 C97,-14.6 98.4,-17 99,-20", "M70,-9 L72,2 M81,-9 L84,0");
        const string body = "M-34,-2 C-44,-26 -26,-46 2,-46 C34,-50 66,-40 68,-20 C69,-6 58,1 40,1 L-18,1 Z";
        s.Fill(body, Gold);
        s.Clip(body);
        s.Coat("M-40,10 L-40,2 C-10,-7 44,-7 76,-16 L76,10 Z", Deep);
        s.Coat("M-40,14 L-40,5 C-10,-1 44,-1 76,-9 L76,14 Z", Tip, 7);
        s.Coat("M-30,-56 C-24,-28 -2,-21 22,-21 C44,-21 58,-32 62,-56 Z", White, 7);
        s.Line("M6,-31 l3,4 M14,-28 l3,4 M22,-31 l-2,4 M30,-28 l2,3", Light, 2.6);
        s.Pop();
        // Hind legs, spread and in the air
        Limb(s, 50, -26, 34, 38, true); Limb(s, 34, -32, 4, 34, true);
        // One forepaw folded, one going for it
        Limb(s, -6, -36, -8, 25, true);
        Limb(s, -20, -34, -28 + lx * 26, 30 + 30 * reach, true);
        s.Place(-42 + lx * 2, -27, -15 + lx * 5);
        Head(s, lx, Math.Min(ly, -0.3), pupil, 0); s.Pop();
    }
    /// <summary>A short leg from a joint, angled from straight up, ending in a dark sole.</summary>
    private static void Limb(Sketch s, double x, double y, double turn, double length, bool sole)
    {
        s.Place(x, y, turn);
        string leg = FormattableString.Invariant($"M-9,4 C-9,{-length * 0.5:0.#} -8,{-length + 8:0.#} -9,{-length:0.#} C-9,{-length - 11:0.#} 9,{-length - 11:0.#} 9,{-length:0.#} C8,{-length + 8:0.#} 10,{-length * 0.5:0.#} 10,4 Z");
        s.Fill(leg, Gold);
        double bar = -length + 13;
        s.Line(FormattableString.Invariant($"M-8,{bar:0.#} Q-2,{bar + 3:0.#} 2,{bar + 1:0.#} M-8,{bar + 7:0.#} Q-2,{bar + 10:0.#} 2,{bar + 8:0.#}"), Tip, 2.4);
        if (sole)
        {
            s.Oval(0, -length - 0.5, 6.2, 5.4, Dark);
            s.Oval(-5.4, -length - 5.6, 2.1, 2.4, Dark); s.Oval(0, -length - 7.4, 2.2, 2.5, Dark); s.Oval(5.4, -length - 5.6, 2.1, 2.4, Dark);
        }
        s.Pop();
    }

    private static void Curled(Sketch s)
    {
        const string body = "M-62,-8 C-66,-40 -34,-58 4,-58 C44,-58 70,-38 68,-14 C67,-2 58,2 44,2 L-40,2 C-54,2 -61,0 -62,-8 Z";
        s.Fill(body, Gold);
        s.Clip(body);
        s.Coat("M-50,-68 L76,-72 L84,8 L60,8 C64,-22 40,-43 -50,-46 Z", Deep);
        s.Coat("M-30,-74 L76,-76 L90,-2 L70,-2 C68,-34 40,-53 -30,-56 Z", Tip);
        Ticks(s, "M2,-45 l5,5 M15,-45 l5,5 M28,-42 l5,6 M40,-36 l4,6 M9,-35 l4,6 M23,-32 l4,6 M50,-26 l3,6 M36,-24 l3,6");
        s.Pop();
        // Hind foot tucked up under the chin: only its dark sole shows
        s.Oval(12, -6, 15, 8, Tip); s.Oval(5, -6, 6, 5, Dark);
        s.Place(-27, -25, 16);
        Head(s, 0, 0.6, 0, 1); s.Pop();
        Tail(s, "M62,-10 C50,5 24,4 2,1", "M14,2.6 C10,2.4 6,1.6 2,1", "M46,-6 L48,6 M34,-4 L35,7");
        // One foreleg over the face
        s.Fill("M10,-41 C-4,-47 -16,-38 -28,-25 C-38,-14 -44,-8 -47,-3 C-51,5 -38,9 -31,2 C-20,-9 0,-16 12,-24 Z", Gold);
        s.Fill("M-37,-14 C-42,-9 -45,-6 -47,-3 C-51,5 -38,9 -31,2 L-27,-3 C-28,-9 -32,-13 -37,-14 Z", Light);
        s.Line("M10,-41 C-4,-47 -16,-38 -28,-25 C-38,-14 -44,-8 -47,-3", Deep, 1.8);
        s.Line("M-13,-37 L-7,-28 M-21,-31 L-14,-22", Tip, 2.6);
        s.Line("M-43,2 L-40,-2 M-37,4 L-34,0", Tip, 1.5);
    }

    private static void Tail(Sketch s, string tail, string tip, string bars)
    {
        s.Line(tail, Ink.Mix(Gold, Tip, 0.6), 17.5); s.Line(tail, Gold, 14); s.Line(bars, Tip, 4.4); s.Line(tip, Dark, 14);
    }
    private static void Ticks(Sketch s, string ticks) => s.Line(ticks, Light, 1.7);

    /// <param name="lid">0 is wide awake, about half is bored, 1 is asleep.</param>
    private static void Head(Sketch s, double lx, double ly, double pupil, double lid)
    {
        s.Fill(Skull, Gold);
        s.Clip(Skull);
        s.Coat("M-50,-54 L50,-54 L50,-14 C36,-26 18,-27 0,-25 C-18,-27 -36,-26 -50,-14 Z", Deep, 7);
        // Muzzle and chin are white, the cheeks stay gold
        s.Coat("M-6,3 C-16,3 -25,9 -26,18 C-27,30 -14,38 0,38 C14,38 27,30 26,18 C25,9 16,3 6,3 Z", White, 5);
        s.Coat("M-28,-13 C-22,-18 -10,-17 -7,-9 C-5,-2 -9,7 -17,7 C-27,7 -33,-6 -28,-13 Z M28,-13 C22,-18 10,-17 7,-9 C5,-2 9,7 17,7 C27,7 33,-6 28,-13 Z", Light, 4);
        s.Coat("M-3,-24 C-2,-10 -4,-2 -3.6,5 L3.6,5 C4,-2 2,-10 3,-24 Z", Deep, 4);
        // The lines that rise from the brow
        s.Fill("M-3.2,-16 C-6,-23 -6.4,-29 -4.2,-37 L-1.6,-37 C-2.6,-29 -2.6,-23 -3.2,-16 Z M3.2,-16 C6,-23 6.4,-29 4.2,-37 L1.6,-37 C2.6,-29 2.6,-23 3.2,-16 Z", Dark);
        s.Fill("M-12.4,-18 C-15.6,-23 -16,-29 -13.4,-37 L-10,-37 C-11.6,-29 -11.4,-24 -12.4,-18 Z M12.4,-18 C15.6,-23 16,-29 13.4,-37 L10,-37 C11.6,-29 11.4,-24 12.4,-18 Z", Dark);
        s.Fill("M-21,-18.6 C-24,-22 -24.6,-26 -22.6,-31 L-20,-31 C-21,-26 -20.8,-22 -21,-18.6 Z M21,-18.6 C24,-22 24.6,-26 22.6,-31 L20,-31 C21,-26 20.8,-22 21,-18.6 Z", Tip);
        s.Line("M-30,0 C-34,0 -37,1.4 -42,4 M-29,7 C-33,8.4 -36,11 -39,15 M30,0 C34,0 37,1.4 42,4 M29,7 C33,8.4 36,11 39,15", Tip, 2.2);
        s.Pop();
        // Small ears, set wide, with dark edges
        s.Fill("M-28,-29.5 L-28.4,-36.5 Q-27.4,-38.6 -25,-37.2 L-18.6,-32.6 Z M28,-29.5 L28.4,-36.5 Q27.4,-38.6 25,-37.2 L18.6,-32.6 Z", Ear);
        s.Line("M-31.6,-31 L-31.5,-37 Q-30,-42.5 -25,-40 L-22,-38 M31.6,-31 L31.5,-37 Q30,-42.5 25,-40 L22,-38", Dark, 1.9);
        foreach (int side in new[] { -1, 1 })
        {
            double x = side * 16, y = -4;
            if (lid >= 1)
            {
                s.Line(side < 0 ? "M-24,-3 Q-16,4 -7.5,-1" : "M24,-3 Q16,4 7.5,-1", Dark, 2.8);
                continue;
            }
            s.Line(side < 0 ? "M-8,1 L-5.6,4.4 M-25,-6 L-27,-7" : "M8,1 L5.6,4.4 M25,-6 L27,-7", Dark, 1.8);
            s.Oval(x, y, 10.9, 10.8, Dark);
            s.Context.PushClip(new EllipseGeometry(new(x, y), 9.5, 9.4));
            s.Oval(x, y, 9.5, 9.4, Iris);
            s.Oval(x, y + 5.4, 8.4, 6.6, IrisLight);
            double width = 2.6 + 4 * pupil, px = x + lx * (8.8 - width) * 0.5, py = y + ly * 1.8;
            s.Oval(px, py, width, 6 + 0.8 * pupil, Dark);
            if (lid > 0)
            {
                s.Context.DrawRectangle(Ink.Brush(Deep), null, new(x - 12, y - 12, 24, 24 * lid));
                s.Line(FormattableString.Invariant($"M{x - 11:0.#},{y - 12 + 24 * lid:0.##} L{x + 11:0.#},{y - 12 + 24 * lid:0.##}"), Dark, 2.6);
            }
            else s.Oval(px + 2.2, py - 3.4, 2.1, 2.1, White);
            s.Pop();
        }
        s.Context.DrawGeometry(Ink.Brush(Nose), Sketch.Pen(Dark, 1.5), Sketch.Path("M-5,6 Q0,4 5,6 Q4.2,10.4 0,12 Q-4.2,10.4 -5,6 Z"));
        s.Line("M0,12 L0,14.6 M0,14.6 Q-2.4,18.6 -7.6,17 M0,14.6 Q2.4,18.6 7.6,17", Dark, 1.7);
        s.Oval(-10.5, 12, 0.9, 0.9, Tip); s.Oval(-13.6, 14.4, 0.9, 0.9, Tip); s.Oval(10.5, 12, 0.9, 0.9, Tip); s.Oval(13.6, 14.4, 0.9, 0.9, Tip);
        s.Line("M-19,12 Q-34,8 -50,9 M-19,15.4 Q-34,15 -48,20 M19,12 Q34,8 50,9 M19,15.4 Q34,15 48,20", White, 1);
    }
}
