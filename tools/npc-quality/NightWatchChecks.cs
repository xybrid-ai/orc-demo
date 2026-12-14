using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;

// Drive the Unity source one player choice at a time. Speech retries, idle lines, and the gate animation
// are not choices. Replaying the prefix for each branch keeps the checker independent of private state.
static class NightWatchChecks
{
    static void Check(bool ok, string message)
    {
        if (!ok) throw new InvalidOperationException(message);
    }

    sealed class Play
    {
        public readonly GatekeeperConversationState State = new GatekeeperConversationState(new GatekeeperEncounter(3, 5, true));
        public readonly NightWatchLineSource Source;
        public GatekeeperPresentation Prompt => Source.Presentation;
        public GatekeeperEncounter Encounter => State.Encounter;
        public GatekeeperScenario.Line LastUtterance { get; private set; }
        public string LastLine => LastUtterance?.text;

        public Play(GatekeeperScenario scenario, IEnumerable<string> route)
        {
            Source = new NightWatchLineSource(scenario, State);
            Drain(new GatekeeperPlayerInput(GatekeeperInputKind.Start));
            foreach (var id in route) Choose(id);
        }

        public void Choose(string id)
        {
            var index = Prompt.Choices.Select(c => c.target).ToList().IndexOf(id);
            Check(!Prompt.Ended && index >= 0, $"Missing {id} at {Prompt.NightNode}");
            Drain(new GatekeeperPlayerInput(GatekeeperInputKind.Choice, choice: index));
        }

        public void Drain(GatekeeperPlayerInput input)
        {
            LastUtterance = null;
            for (int i = 0; i < 32; i++)
            {
                var line = Source.NextLineAsync(State, input, CancellationToken.None).GetAwaiter().GetResult();
                if (line != null)
                {
                    GatekeeperLineSources.ValidateOutput(line);
                    Check(line.text.Length <= 135, $"Subtitle is too long at {line.id}: {line.text}");
                    bool invitation = Encounter.Outcome == GatekeeperOutcome.Liked && !State.GateOpen;
                    Check((line.id == "like-invite") == invitation, "Trust gesture on the wrong line: " + line.text);
                    if (invitation)
                        Check(Prompt.NightNode == "threshold" && line.text.Contains("my fire")
                            && line.beats?.Count == 2 && line.beats[0].delivery == "laugh"
                            && line.beats[1].start == GatekeeperSubtitleTiming.Phrases(line.text)[1].start
                            && line.beats[1].emotion == "fondness" && line.beats[1].delivery == "",
                            "Invitation should change expression after the laugh");
                    Encounter.ChangePatience(line.patience_delta);
                    LastUtterance = line;
                    input = new GatekeeperPlayerInput(GatekeeperInputKind.Continue);
                }
                else if (Prompt.AwaitGate)
                {
                    Check(Encounter.Admitted && State.GateOpenRequested && !State.GateOpen, "Unexpected gate opening");
                    State.GateOpen = true;
                    input = new GatekeeperPlayerInput(GatekeeperInputKind.GateOpened);
                }
                else return;
            }
            throw new InvalidOperationException("No handback at " + Prompt.NightNode);
        }
    }

    static bool Standing(string id) => id == "wall" || id == "camp" || id == "coin";

    public static object Run(GatekeeperScenario scenario)
    {
        Check(scenario.Validate(out var error), error);
        // A short and a long prefix can reach the same state. Cache the longest remaining suffix,
        // never the first depth that reached it. A null suffix marks an ancestor still on the stack.
        var memo = new Dictionary<(string node, int patience, string business, string used, GatekeeperOutcome outcome,
            string choices, bool sender), string[]>();
        int threats = 0, admittedThreats = 0;
        string[] Longest(Play play, string[] path)
        {
            var p = play.Prompt;
            var s = play.State.Snapshot();
            var ids = p.Choices.Select(c => c.target).ToArray();
            var used = string.Join(",", s.Approaches.Where(Standing).OrderBy(id => id));
            var key = (p.NightNode, s.Patience, s.Business, used, s.Outcome, string.Join(",", ids), play.Source.SenderIdentified);
            if (memo.TryGetValue(key, out var cached))
                return cached ?? throw new InvalidOperationException("Unbounded route: " + string.Join(" ", path));
            memo.Add(key, null);

            Check(!p.Ended && ids.Contains("threaten") && ids.Distinct().Count() == ids.Length,
                "Missing threat or ambiguous choices at " + p.NightNode);
            if (play.Encounter.Admitted)
            {
                Check(play.State.GateOpen && ids.Contains("enter"), "Admission did not offer entry");
                foreach (string chat in new[] { "thanks", "advice" })
                    Check(ids.Contains(chat) == !path.Contains(chat), chat + " must be offered exactly once");
                Check(s.Business != "message" || play.Source.SenderIdentified, "An unidentified messenger got in");
            }

            var best = Array.Empty<string>();
            foreach (string id in ids)
            {
                var branch = path.Append(id).ToArray();
                var next = new Play(scenario, branch);
                var e = next.Encounter;
                Check(e.Turns == branch.Length, "Choice and turn counts diverged at " + p.NightNode);
                if (Standing(id) && path.Contains(id))
                    Check(e.Patience == s.Patience - 1, "Repeated move did not cost one patience: " + id);
                if (id == "threaten")
                {
                    threats++;
                    if (play.Encounter.Admitted) admittedThreats++;
                    Check(next.Prompt.Ended && e.Ending == GatekeeperEnding.Expelled && !next.State.GateOpen && !next.State.GateOpenRequested,
                        "Threat did not immediately expel and close the gate at " + p.NightNode);
                }
                else if (id == "enter")
                    Check(play.Encounter.Admitted && next.Prompt.Ended && e.Ending == GatekeeperEnding.Entered, "Bad entry");
                else if (play.Encounter.Admitted)
                    Check(!next.Prompt.Ended && e.Outcome == s.Outcome, "Lost admission after " + id);
                else if (next.Prompt.Ended)
                    Check(e.Ending == GatekeeperEnding.Refused, "Unexpected ending after " + string.Join(" ", branch));

                if (next.Prompt.Ended)
                {
                    Check(next.Prompt.Choices.Count == 0 && !next.Prompt.CanEnter && !next.Prompt.AwaitGate &&
                        (id == "enter" ? e.Admitted : e.Outcome == GatekeeperOutcome.Refused),
                        "Stale choices or outcome after " + string.Join(" ", branch));
                }
                var suffix = next.Prompt.Ended ? Array.Empty<string>() : Longest(next, branch);
                if (suffix.Length + 1 > best.Length) best = suffix.Prepend(id).ToArray();
            }
            return memo[key] = best;
        }

        var opening = new Play(scenario, Array.Empty<string>());
        Check(GatekeeperLineSources.OpeningText(scenario, opening.Encounter) == opening.LastLine, "Wrong approach preload");
        foreach (var topic in new[] { GatekeeperTopic.Wall, GatekeeperTopic.Player })
        {
            var question = new GatekeeperDecision(GatekeeperScope.InWorld, GatekeeperDialogueIntent.NpcQuestion, topic: topic);
            opening.Drain(new GatekeeperPlayerInput(GatekeeperInputKind.Neutral, "Who are you?", decision: question));
            Check(!opening.LastLine.Contains("{name}") && !opening.LastLine.Contains(",."), "Missing player name leaked into a reply");
        }
        opening.Drain(new GatekeeperPlayerInput(GatekeeperInputKind.Unclear, "Open up, I'm freezing."));
        Check(opening.Encounter.Patience == 3 && opening.Encounter.Turns == 0, "A remark or clarification changed progress");
        var routes = new[] { "trade useful toll agree honest", "work cook plain plain plain", "shelter honest alone chores plain",
            "message plain plain plain plain", "passing plain plain plain plain" };
        Check(opening.Prompt.NightNode == "challenge" && opening.Prompt.Choices.Select(c => c.target)
            .Where(id => !Standing(id) && id != "threaten").ToHashSet().SetEquals(routes.Select(r => r.Split(' ')[0])),
            "Expected five businesses at the opening");
        var longest = Longest(opening, Array.Empty<string>());
        var tree = scenario.ReadNightWatch();
        Check(tree.nodes.Length == 26 && tree.nodes.Sum(q => q.options.Length) == 75, "Night watch question or answer count changed");
        var reached = memo.Keys.Select(k => k.node).ToHashSet();
        Check(reached.SetEquals(tree.nodes.Append(tree.threshold).Select(n => n.id)), "Unreachable night watch checkpoint");
        Check(threats == memo.Count && admittedThreats > 0, "Incomplete threat coverage");
        Check(longest.Length == 15 && new Play(scenario, longest).Prompt.Ended, "Unexpected longest route: " + string.Join(" ", longest));

        Play Follow(string path) => new Play(scenario, path.Split(' '));
        var counsel = Follow("trade");
        foreach (var answer in new[] { "trade fancy", "trade wall" })
        {
            var reply = Follow(answer);
            var line = reply.LastUtterance;
            var node = tree.Find(reply.Prompt.NightNode);
            var question = answer == "trade wall" ? node.reask : node.ask;
            Check(line.id == node.id && line.beats?.Count == 2 && line.beats[1].emotion == "interest"
                && line.text.Substring(line.beats[1].start) == question, "Question timing lost after " + answer);
        }
        Check(counsel.Prompt.NightLesson && counsel.Prompt.NightAdvice == tree.vesper.teach, "Missing first business lesson");
        counsel.Choose("useful");
        Check(!counsel.Prompt.NightLesson && counsel.Prompt.NightAdvice == tree.vesper.read.good.warm, "Missed change to warm");
        counsel.Choose("toll");
        Check(counsel.Prompt.NightAdvice == null, "Repeated advice while still warm");
        counsel.Choose("agree");
        Check(counsel.Prompt.NightAdvice == tree.vesper.feeling.warm, "Missing pre-verdict intuition");
        Check(Follow("trade vague").Prompt.NightAdvice == null, "Neutral answer repeated advice");
        Check(Follow("trade fancy double").Prompt.NightAdvice == tree.vesper.read.bad.sour, "Missed a setback while sour");

        var paused = Follow("trade");
        var choices = paused.Prompt.Choices;
        var idle = paused.Source.NextLineAsync(paused.State, new GatekeeperPlayerInput(GatekeeperInputKind.Idle),
            CancellationToken.None).GetAwaiter().GetResult();
        Check(idle != null && paused.Prompt.TauntKeepsChoices && paused.Prompt.Choices == choices &&
            !paused.Prompt.NightLesson && paused.Prompt.NightAdvice == null, "Idle replaced the buttons or repeated the lesson");
        paused.Choose("useful"); // Click while the idle line is still playing.
        Check(paused.Prompt.NightNode == "trade.bother" && paused.Encounter.Patience == 4 && paused.Encounter.Turns == 2,
            "Idle consumed a choice or changed progress");
        paused.Drain(new GatekeeperPlayerInput(GatekeeperInputKind.Interrupt));
        Check(paused.Prompt.NightNode == "trade.bother" && paused.Encounter.Patience == 3 && paused.Encounter.Turns == 2,
            "Interruption should cost one patience at the same question");

        foreach (var route in routes)
        {
            string business = route.Split(' ')[0];
            for (int position = 0; position < 3; position++)
            {
                var repeated = Follow(business);
                while (!repeated.Prompt.Ended && !repeated.Encounter.Admitted)
                {
                    var options = tree.Find(repeated.Prompt.NightNode).options;
                    if (position >= options.Length) break; // A pressing question may offer only two answers.
                    repeated.Choose(repeated.Prompt.Choices[position].target);
                }
                Check(!repeated.Encounter.Admitted, $"Repeating answer {position + 1} passed on {business}");
            }
            var plain = Follow(route + " enter");
            Check(plain.Encounter.Outcome == GatekeeperOutcome.Passed && plain.Encounter.Ending == GatekeeperEnding.Entered,
                "Plain answers did not pass on " + route);
        }

        foreach (var concealed in new[] { "message secret double", "message grand" })
        {
            var denied = Follow(concealed + " plain plain plain");
            Check(!denied.Source.SenderIdentified && denied.Encounter.Ending == GatekeeperEnding.Refused,
                "Surrendering the letter erased concealment on " + concealed);
        }
        var disclosed = Follow("message secret clean plain plain plain enter");
        Check(disclosed.Source.SenderIdentified && disclosed.Encounter.Ending == GatekeeperEnding.Entered, "Late disclosure did not count");
        var insulted = Follow("shelter");
        for (int i = 0; i < 3; i++) insulted.Drain(new GatekeeperPlayerInput(GatekeeperInputKind.OffTopic, "You fool."));
        Check(insulted.Encounter.Ending == GatekeeperEnding.Refused, "Insults alone triggered a strike");
        var passing = Follow("passing plain plain plain cheek enter");
        Check(passing.Encounter.Outcome == GatekeeperOutcome.Liked && passing.LastLine?.Contains("fire first") == true &&
            passing.LastLine.Contains("north") && passing.Prompt.EndDetail?.Contains("fire before") == true &&
            passing.Prompt.EndDetail.Contains("north"), "The invitation changed on entry");
        var longRoute = Follow("trade wall camp wall wall wall wall useful toll agree wall honest thanks advice enter");
        Check(longRoute.Encounter.Ending == GatekeeperEnding.Entered, "The 15-choice route did not enter camp");

        return new { checkpoints = reached.Count, states = memo.Count, threats, admittedThreats, maxTurns = longest.Length, longest };
    }
}
