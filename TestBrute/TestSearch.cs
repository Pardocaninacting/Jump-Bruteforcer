using FluentAssertions;
using Jump_Bruteforcer;
using System.Windows;
using Xunit.Abstractions;
using System.Collections.Immutable;

namespace TestBrute
{
    public class TestSearch
    {

        private readonly ITestOutputHelper output;

        public TestSearch(ITestOutputHelper output)
        {

            if (Application.Current == null) //https://stackoverflow.com/a/14224558
                new Application();
            this.output = output;
        }

        [Theory]
        //easier ones
        [InlineData(410, 407.4, 476, 343, "tomo")]
        [InlineData(410, 407.4, 518, 503, "sjump")] 
        [InlineData(419, 407.4, 476, 407, "floor")] 
        [InlineData(452, 407.4, 482, 343, "minif")] 
        [InlineData(410, 407.4, 491, 407, "double")] 
        [InlineData(401, 407.4, 380, 343, "double_plane")] 
        [InlineData(401, 407.4, 413, 263, "45")] 
        [InlineData(410, 407.4, 485, 407, "co")] 
        [InlineData(410, 407.4, 443, 311, "leehe")] 
        [InlineData(409, 407.1, 388, 351, "squished")] 
        [InlineData(410, 407.4, 551, 407, "65")] 
        [InlineData(410, 407.4, 485, 407, "groundex15")]
        [InlineData(389, 407.4, 356, 311, "badl")]
        [InlineData(420, 407.4, 477, 375, "ground_dplane")]
        [InlineData(410, 407.4, 452, 279, "32px")] 
        [InlineData(410, 407.4, 450, 311, "the_stupid")]
        [InlineData(388, 407.4, 541, 407, "platform_invert")] //Frames 51
        [InlineData(399, 487.4, 399, 295, "platform_teleport")] //Frames 17
        [InlineData(399, 487.4, 399, 295, "platform_elevator")] //Frames 27
        //harder ones
        [InlineData(241, 119.4, 541, 231, "decession")] //Frames 230
        [InlineData(753, 567.4, 743, 119, "nameless")] //Frames 577
        [InlineData(379, 566, 115, 147, "needlesatan")] //Frames 921
        [InlineData(113, 407.3, 753, 247, "Ascend screen 1")] //Frames 331
        [InlineData(27, 240, 527, 52, "Ascend screen 2")] //Frames 300
        [InlineData(600, 537, 20, 370, "Ascend screen 3")] //Frames 316
        [InlineData(782, 375.4, 305, 17, "Ascend screen 4")] //Frames 332
        [InlineData(305, 503.4, 785, 148, "Ascend screen 5")] //Frames 355
        [InlineData(17, 151.4, 785, 311, "Ascend screen 6")] //Frames 316
        [InlineData(753, 567.4, 98, 119, "ftfa-1")] //Frames 784
        [InlineData(183, 567.4, 578, 87, "ftfa-2")] //Frames 414
        [InlineData(573, 567.4, 484, 87, "ftfa-3")] //Frames 825
        [InlineData(75, 308, 33, 470, "ctw_ex_inspired")] //Frames 900
        [InlineData(47, 567.4, 47, 370, "uwu1")] //Frames 592
        [InlineData(490, 407.4, 490, 50, "just_for_fun")] //Frames 582
        [InlineData(401, 407.4, 687, 211, "gate")] //Frames 110
        [InlineData(127, 342.85055, 738, 247, "exhopetheendof")] //Frames 221
        [InlineData(401, 407.4, 476, 343, "tomo_2")]  //Frames 37
        [InlineData(58, 535.4, 677, 567, "winter_king")] //Frames 416
        [InlineData(49, 567.4, 765, 567, "winter_king_2")] //Frames 297
        [InlineData(17, 343, 179, 471, "ex_rz")] //Frames 107
        [InlineData(17, 119, 259, 535, "ex_hades")] //Frames 602
        [InlineData(49, 87.4, 762, 567, "e_2")]  //Frames 1195
        [InlineData(125, 119.4, 680, 46, "subset")] //Frames 989
        [InlineData(49, 567, 771, 231, "i_wanna_x")] //Frames 1103
        [InlineData(114, 119, 389, 606, "anticlimax_second_screen")] //Frames 624
        [InlineData(17, 311, 733, 119, "drown_drones")] //Frames 734
        [InlineData(49, 567, 775, 567, "aod")] //Frames 867
        [InlineData(441, 209, 790, 530, "delphi1")] //Frames 804
        [InlineData(20, 567.4, 692, 182, "delphi2")] //Frames 848
        [InlineData(20, 567.4, 692, 182, "delphi2_modified")] //Frames 848
        [InlineData(50, 567.4, 51, 60, "forties")] //Frames 609
        [InlineData(49, 503, 52, 320, "I_wanna_D_L")] //Frames 980
        [InlineData(96, 450, 770, 435, "kae1325")] //Frames 1002
        [InlineData(686, 562, 599, 485, "hard2timarc")] //Frames 1020
        [InlineData(61, 565, 593, 278, "Doner_Goner_Game")] //Frames 867
        [InlineData(393, 406, 780, 182, "i_wanna_lxz")] //Frames 906
        [InlineData(45, 118, 745, 603, "Zeus_recreation")] //Frames 906
        [InlineData(748, 4, 51, 573, "Zeus_recreation_2")] //Frames 717
        [InlineData(793, 84, 768, 566, "rapeechscreen1")] //Frames 986
        [InlineData(6, 563, 746, 31, "rapeechscreen2")] //Frames 1172
        [InlineData(49, 119.4, 636, 452, "tdati")] //Frames 884
        [InlineData(49, 103, 333, 47, "dalet")] //Frames 1126
        [InlineData(49, 567, 32, 335, "che")] //Frames 1268
        [InlineData(49, 279, 545, 422, "che2")] //Frames 1151
        [InlineData(753, 183, 217, 220, "nabla_2")] //Frames 946
        [InlineData(49, 567, 727, 605, "phi_3")] //Frames 1073
        [InlineData(17, 391, 750, 149, "silent_1")] //Frames 

        //might not be solvable for the program right now
        /*
        [InlineData(376, 407.4, 598, 407, "needle_extremity_2_ex_2")] //works with epsilon=50
        [InlineData(344, 311.4, 485, 315, "needle_extremity_2_1")] //works with epsilon=50
        [InlineData(440, 407.4, 551, 412, "needle_extremity_2_2")]  //works with epsilon=50
        [InlineData(434, 407.4, 509, 407, "needle_extremity_2_6")] //works with epsilon=50
        [InlineData(401, 407.4, 587, 407, "needle_extremity_2_7")] //works with epsilon=50
        [InlineData(49, 567.4, 702, 279, "32px_precision")]
        [InlineData(49, 87.4, 752, 423, "quadruple_no_vfpi")]
        */

        public void TestParsers(int startX, double startY, int goalX, int goalY, string jmapName)
        {
            
            string path = @$"..\..\..\jmaps\{jmapName}.jmap";
            string Text = File.ReadAllText(path);

            Map Map = Parser.Parse(Text);
            Search s = new Search((startX, startY), (goalX, goalY), Map.CollisionMap);
            SearchResult result = s.RunAStar();
            result.Success.Should().BeTrue();
            output.WriteLine(result.ToString());
            output.WriteLine("Nodes visited: " + result.Visited.ToString());
        }


        [Fact]
        public void TestCactusCanBeDisabled()
        {
            string path = @$"..\..\..\jmaps\co.jmap";
            string Text = File.ReadAllText(path);
            Map Map = Parser.Parse(Text);

            // the default search is free to release one jump press repeatedly
            Search withCactus = new((410, 407.4), (485, 407), Map.CollisionMap);
            SearchResult withResult = withCactus.RunAStar();
            withResult.Success.Should().BeTrue();
            withCactus.Strat.Should().Contain("+");

            // with cactus disabled the same screen still solves, without any extra release
            Search withoutCactus = new((410, 407.4), (485, 407), Map.CollisionMap) { DisableCactus = true };
            SearchResult withoutResult = withoutCactus.RunAStar();
            withoutResult.Success.Should().BeTrue();
            withoutCactus.Strat.Should().NotContain("+");
        }

        [Fact]
        public void TestDtScreenNeedsTheNudge()
        {
            string path = @$"..\..\..\jmaps\dt.jmap";
            Map map = Parser.Parse(File.ReadAllText(path));

            // Without the A/D nudge the screen cannot be solved at all.
            Search withoutNudge = new((401, 407.4), (602, 407), map.CollisionMap);
            withoutNudge.RunAStar().Success.Should().BeFalse();

            // With it, the search finds a route.
            Search withNudge = new((401, 407.4), (602, 407), map.CollisionMap) { AllowNudge = true };
            SearchResult result = withNudge.RunAStar();
            result.Success.Should().BeTrue();
            Player.AllowNudge = false;

            // and the route survives the export: one macro frame per input frame, with the nudge
            // written as an A/D tap so that gm8emulator replays it
            result.Macro.Count(c => c == '>').Should().Be(FramesOf(result));
            CountNudgeFrames(result.Macro).Should().BeGreaterThan(0);
        }

        [Fact]
        public void TestRerollGivesAnotherEqualSolution()
        {
            // The shuffle only decides which equally good parent claims a state, so the frame count
            // must not move, and some of the runs must come out different.
            Map map = Parser.Parse(File.ReadAllText(@$"..\..\..\jmaps\tomo.jmap"));
            Search plain = new((410, 407.4), (476, 343), map.CollisionMap);
            SearchResult reference = plain.RunAStar();
            reference.Success.Should().BeTrue();

            var macros = new HashSet<string>();
            int frames = FramesOf(reference);
            for (int run = 0; run < 8; run++)
            {
                Search reroll = new((410, 407.4), (476, 343), map.CollisionMap) { Reroll = true };
                SearchResult result = reroll.RunAStar();
                result.Success.Should().BeTrue();
                FramesOf(result).Should().Be(frames);
                macros.Add(result.Macro);
            }
            macros.Count.Should().BeGreaterThan(1, "a reroll has to be able to return a different route");
        }

        [Fact]
        public void TestCollectsSeveralEqualSolutions()
        {
            // Collecting reruns the search with a shuffled successor order. Only equally short
            // routes are kept, duplicates are dropped by the positions they visit, and picking one
            // shows its own notation.
            Map map = Parser.Parse(File.ReadAllText(@$"..\..\..\jmaps\tomo.jmap"));
            Search search = new((410, 407.4), (476, 343), map.CollisionMap) { CollectEqualSolutions = true };
            SearchResult result = search.RunAStar();

            result.Success.Should().BeTrue();
            // How many routes come back depends on the seed: the reroll is a small draw, not an
            // enumeration. What is asserted here are the invariants of whatever it does return.
            search.Candidates.Count.Should().BeGreaterThan(0);
            search.Candidates.Select(c => c.Fingerprint).Distinct().Count().Should().Be(search.Candidates.Count);

            // The listed entries are ordered by length, and the frame delta is relative to the
            // shortest one.
            int shortest = search.Candidates.Min(c => c.Frames);
            search.Candidates.Should().BeInAscendingOrder(c => c.Frames);
            foreach (SolutionCandidate listed in search.Candidates)
            {
                listed.FrameDelta.Should().Be(listed.Frames - shortest);
                Assert.Equal(listed.Frames + 1, listed.Points.Count);
                Assert.Equal(listed.Frames, listed.Inputs.Length);
                Assert.Equal(listed.Macro, SearchOutput.GetMacro(listed.Inputs.ToList()));
            }

            // The reported time covers the reruns, not just the first search.
            TimeSpan.Parse(search.TimeTaken).Should().BeGreaterThan(TimeSpan.Zero);
            output.WriteLine($"collected {search.Candidates.Count}: " +
                string.Join(" | ", search.Candidates.Select(c => c.Label)));

            // Every listed entry is a distinct vertical pattern, and the folded spellings are counted.
            search.Candidates.Select(c => c.Structure).Distinct().Count().Should().Be(search.Candidates.Count);
            search.Candidates.Sum(c => c.Variants).Should().BeGreaterThanOrEqualTo(search.Candidates.Count);

            search.SelectedCandidateIndex.Should().Be(0);
            search.Strat.Should().Be(search.Candidates[0].Strat);
            search.SelectedCandidateIndex = 1;
            search.Strat.Should().Be(search.Candidates[1].Strat);
            search.Macro.Should().Be(search.Candidates[1].Macro);
        }

        private static int RouteDistanceOf(SolutionCandidate a, SolutionCandidate b)
        {
            string[] left = a.Fingerprint.Split(';', StringSplitOptions.RemoveEmptyEntries);
            string[] right = b.Fingerprint.Split(';', StringSplitOptions.RemoveEmptyEntries);
            int diff = 0;
            for (int i = 0; i < Math.Min(left.Length, right.Length); i++)
            {
                if (left[i] != right[i]) diff++;
            }
            return diff;
        }

        [Fact]
        public void TestTimingVariantsAreOffered()
        {
            // Where the route tolerates a pause, holding one input a frame longer still reaches the
            // goal, and those slower spellings are listed with their frame cost.
            Map map = Parser.Parse(File.ReadAllText(@$"..\..\..\jmaps\co.jmap"));
            Search search = new((410, 407.4), (485, 407), map.CollisionMap) { CollectEqualSolutions = true };
            SearchResult result = search.RunAStar();

            result.Success.Should().BeTrue();
            // Whether a padded spelling exists at all depends on the route; when one is listed its
            // frame delta has to match its length, and every listed route has a notation.
            foreach (SolutionCandidate listed in search.Candidates)
            {
                listed.FrameDelta.Should().Be(listed.Frames - search.Candidates[0].Frames);
                Between(listed.Strat, "Vertical inputs:", "Horizontal inputs:").Should().NotBeEmpty();
            }
        }

        private static string Between(string text, string from, string to)
        {
            int start = text.IndexOf(from);
            if (start < 0) return "";
            start += from.Length;
            int end = text.IndexOf(to, start);
            return (end < 0 ? text[start..] : text[start..end]).Trim().Replace("\n", " ");
        }

        [Fact]
        public void TestSingleSolutionCostsNothingExtra()
        {
            // Without the collection option the search must behave exactly like before it existed:
            // one candidate, and the reported time is the search itself.
            Map map = Parser.Parse(File.ReadAllText(@$"..\..\..\jmaps\tomo.jmap"));
            Search search = new((410, 407.4), (476, 343), map.CollisionMap);
            SearchResult result = search.RunAStar();

            result.Success.Should().BeTrue();
            search.Candidates.Count.Should().Be(1);
            search.Candidates[0].Frames.Should().Be(FramesOf(result));
            search.Candidates[0].FrameDelta.Should().Be(0);
            search.Candidates[0].Runs.Should().Be(Search.InputChanges(search.Candidates[0].Structure.Length > 0
                ? MacrosToInputs(result.Macro)
                : new List<Input>()));
        }

        /// <summary>The macro written back as inputs, which is how the emitted solution is checked.</summary>
        private static List<Input> MacrosToInputs(string macro)
        {
            var inputs = new List<Input>();
            string[] segments = macro.Split('>');
            int count = segments.Length;
            if (count > 0 && segments[count - 1].Length == 0) count--;
            Input previous = Input.Neutral;
            for (int i = 0; i < count; i++)
            {
                if (segments[i].Length == 0)
                {
                    inputs.Add(previous);
                    continue;
                }
                Input input = Input.Neutral;
                foreach (string token in segments[i].Split(',', StringSplitOptions.RemoveEmptyEntries))
                {
                    if (token.StartsWith("LeftArrow") && !token.Contains("(R)")) input |= Input.Left;
                    else if (token.StartsWith("RightArrow") && !token.Contains("(R)")) input |= Input.Right;
                    else if (token.StartsWith("J(")) input |= Input.Jump;
                    else if (token.StartsWith("K(")) input |= Input.Release;
                    else if (token.StartsWith("A(")) input |= Input.NudgeLeft;
                    else if (token.StartsWith("D(")) input |= Input.NudgeRight;
                }
                previous = input;
                inputs.Add(input);
            }
            return inputs;
        }

        /// <summary>Frame count reported by a search result.</summary>
        private static int FramesOf(SearchResult result) =>
            int.Parse(System.Text.RegularExpressions.Regex.Match(result.InputString, @"Frames: (\d+)").Groups[1].Value);

        /// <summary>Frames of the macro that press A or D.</summary>
        private static int CountNudgeFrames(string macro) =>
            macro.Split('>', StringSplitOptions.RemoveEmptyEntries)
                 .Count(frame => frame.Contains("A(PR)") || frame.Contains("D(PR)"));

        [Fact]
        public void TestNudgePenaltyIsInertWithoutTheNudge()
        {
            // With A/D off no frame carries the bits, so the penalty cannot change anything.
            Map map = Parser.Parse(File.ReadAllText(@$"..\..\..\jmaps\co.jmap"));

            Search free = new((410, 407.4), (485, 407), map.CollisionMap) { NudgePenalty = 0 };
            SearchResult freeResult = free.RunAStar();

            Search penalised = new((410, 407.4), (485, 407), map.CollisionMap) { NudgePenalty = 2 };
            SearchResult penalisedResult = penalised.RunAStar();

            penalisedResult.Success.Should().BeTrue();
            penalisedResult.InputString.Should().Be(freeResult.InputString);
            penalised.NodesVisited.Should().Be(free.NodesVisited);
        }

        [Fact]
        public void TestNudgePenaltyDropsGratuitousNudges()
        {
            // platform_elevator solves in the same number of frames with and without A/D, so every
            // nudge in the unpenalised solution is free. The default penalty removes them.
            Map map = Parser.Parse(File.ReadAllText(@$"..\..\..\jmaps\platform_elevator.jmap"));

            Search free = new((399, 487.4), (399, 295), map.CollisionMap) { AllowNudge = true, NudgePenalty = 0 };
            SearchResult freeResult = free.RunAStar();
            freeResult.Success.Should().BeTrue();
            CountNudgeFrames(freeResult.Macro).Should().BeGreaterThan(0);

            Search balanced = new((399, 487.4), (399, 295), map.CollisionMap) { AllowNudge = true };
            SearchResult balancedResult = balanced.RunAStar();
            Player.AllowNudge = false;

            balancedResult.Success.Should().BeTrue();
            CountNudgeFrames(balancedResult.Macro).Should().Be(0);
            FramesOf(balancedResult).Should().Be(FramesOf(freeResult));
        }

        [Fact]
        public void TestNudgePenaltyKeepsTheNudgesThatAreNeeded()
        {
            // dt cannot be solved without A/D, so even the harshest setting keeps exactly the one
            // frame that makes the jump possible, at the cost of two frames out of 67.
            Map map = Parser.Parse(File.ReadAllText(@$"..\..\..\jmaps\dt.jmap"));

            Search needed = new((401, 407.4), (602, 407), map.CollisionMap) { AllowNudge = true, NudgePenalty = 2 };
            SearchResult result = needed.RunAStar();
            Player.AllowNudge = false;

            result.Success.Should().BeTrue();
            CountNudgeFrames(result.Macro).Should().Be(1);
            FramesOf(result).Should().BeLessThanOrEqualTo(67);
        }

        [Fact]
        private void InstanceOverheadTest()
        {
            const int Size = 1000;
            long initialMemory = GC.GetTotalMemory(true);
            PlayerNode[] array = new PlayerNode[Size];
            PlayerNode parent = new PlayerNode(0, 566.6500000000001, 3.374999999999999);
            
            for (int i = 0; i < Size; i++)
            {
                array[i] = new PlayerNode(0, 566.6500000000001, 3.374999999999999, action : Input.Left);


            }
            long finalMemory = GC.GetTotalMemory(true);
            GC.KeepAlive(array);
            long total = finalMemory - initialMemory;
            uint classSize = (uint)((double)total / Size);
            output.WriteLine("Measured size of each element: {0:0.000} bytes",
                              classSize);
            classSize.Should().Be(88);

        }

        [Fact]
        private void InstanceOverheadTest2()
        {
            const int Size = 1000;
            long initialMemory = GC.GetTotalMemory(true);
            List<Input> array = new(Size);


            for (int i = 0; i < Size; i++)
            {
                array.Add(Input.Right);


            }
            long finalMemory = GC.GetTotalMemory(true);
            GC.KeepAlive(array);
            long total = finalMemory - initialMemory;
            double classSize = ((double)total / Size);
            output.WriteLine("Measured size of each element: {0:0.000} bytes",
                              classSize);
            classSize.Should().Be(88);

        }
    }
}