using System.Collections.Immutable;
using System.Windows.Media;

namespace Jump_Bruteforcer
{
    /// <summary>
    /// One essentially different solution of a screen.
    ///
    /// Candidates are grouped by the vertical structure of their input sequence, because that is
    /// what tells two solutions apart: the horizontal part differs mostly by one frame micro
    /// movements that visit slightly different pixels on the way to the same place, while a
    /// different jump pattern is a different route. One entry per group is kept, and how many
    /// spellings were folded into it is reported through
    /// <see cref="Variants"/>.
    /// </summary>
    public sealed class SolutionCandidate
    {
        public SolutionCandidate(int index, int frames, int runs, int frameDelta, string macro, string strat,
            PointCollection points, string fingerprint, string structure)
        {
            Index = index;
            Frames = frames;
            Runs = runs;
            FrameDelta = frameDelta;
            Macro = macro;
            Strat = strat;
            Points = points;
            Fingerprint = fingerprint;
            Structure = structure;
        }

        /// <summary>Position in the list, shown to the user.</summary>
        public int Index { get; }
        public PhysicsMode Physics { get; init; }
        public byte? AppleStart { get; init; }
        /// <summary>Bit t indicates a successful full replay at animated start tick t.</summary>
        public uint ValidAppleStarts { get; init; }
        internal GoalTiming? Timing { get; set; }
        public int Frames { get; }
        /// <summary>Input changes, i.e. how many runs the notation is written in.</summary>
        public int Runs { get; }
        /// <summary>Frames this solution costs compared to the shortest one collected.</summary>
        public int FrameDelta { get; }
        public string Macro { get; }
        public string Strat { get; }
        public PointCollection Points { get; }
        // Input i produces Points[i + 1]. Keep the actual flags, including simultaneous events.
        internal ImmutableArray<Input> Inputs { get; init; } = ImmutableArray<Input>.Empty;
        internal InputSimplifier.Effort Effort => InputSimplifier.Measure(Inputs);
        /// <summary>The positions visited, used to tell two spellings of one route apart.</summary>
        public string Fingerprint { get; }
        /// <summary>The vertical structure, which is what makes two solutions different routes.</summary>
        public string Structure { get; }
        /// <summary>How many spellings of this route were collected.</summary>
        public int Variants { get; set; } = 1;

        /// <summary>How the candidate is listed in the UI. Kept short: the structure can be long.</summary>
        public string Label => FormatLabel(UI.TextCatalog.English);

        internal string FormatLabel(UI.TextCatalog text)
        {
            int actions = Effort.Actions;
            return $"#{Index}  {Frames}f" + (FrameDelta > 0 ? $" (+{FrameDelta}f)" : "")
                + text.Format(actions == 1 ? "Route.Actions" : "Route.ActionsMany", actions)
                + (Variants > 1 ? text.Format("Route.Variants", Variants) : "");
        }
    }
}
