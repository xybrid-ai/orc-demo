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

        // One line without its hand-back, so the presentation it plays under can still be checked.
        public GatekeeperScenario.Line Say(GatekeeperPlayerInput input)
        {
            var line = Source.NextLineAsync(State, input, CancellationToken.None).GetAwaiter().GetResult();
            Check(line != null, $"No line for {input.Kind} at {Prompt.NightNode}");
            GatekeeperLineSources.ValidateOutput(line);
            Check(line.text.Length <= NightWatchTree.MaxLine, $"Subtitle is too long at {line.id}: {line.text}");
            Encounter.ChangePatience(line.patience_delta);
            LastUtterance = line;
            return line;
        }
        public IReadOnlyList<string> History => State.Snapshot().History;
        public string Targets => string.Join(",", Prompt.Choices.Select(c => c.target));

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
                    Check((line.delivery == NightWatchPerformance.Smirk) == invitation,
                        "Only a successful invitation should get a smirk: " + line.text);
                    Check(line.delivery != "laugh" && line.emotion != "fondness" && line.emotion != "amusement"
                        && (line.beats == null || line.beats.All(b => b.delivery != "laugh" && b.delivery != NightWatchPerformance.Smirk
                            && b.emotion != "fondness" && b.emotion != "amusement")), "Sustained smile or repeated gesture: " + line.text);
                    if (invitation)
                        Check(Prompt.NightNode == "threshold" && line.text.Contains("my fire")
                            && line.emotion == "interest" && line.beats == null, "Invitation must settle back to watchfulness");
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
        var samples = new Dictionary<string, string[]>(); // The first route found to each checkpoint.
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
            if (!samples.ContainsKey(p.NightNode)) samples.Add(p.NightNode, path);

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
        Check(opening.Prompt.NightAdvice == "Easy. Tell him why you're here.", "Wrong advice after the challenge");
        var beats = opening.LastUtterance.beats;
        var phrases = GatekeeperSubtitleTiming.Phrases(opening.LastLine);
        Check(phrases.Count == 3 && beats?.Count == 3 && beats[0].start == 0 && beats[0].emotion == "menace"
            && beats[1].start == phrases[1].start && beats[1].emotion == "menace" && beats[1].intensity > beats[0].intensity
            && beats[2].start == phrases[2].start && beats[2].emotion == "suspicion", "Lost the warning or the guarded question");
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
        CheckTakes(scenario);
        var wolves = Follow("shelter honest");
        Check(wolves.Prompt.NightAdvice == null, "Leave the security question to the player");
        foreach (var kind in new[] { GatekeeperInputKind.Idle, GatekeeperInputKind.Unclear })
        {
            wolves.Drain(new GatekeeperPlayerInput(kind));
            Check(wolves.LastUtterance.beats[1].emotion == "suspicion" && wolves.LastUtterance.delivery == "",
                "Repeat the security question without replaying the raised brow");
        }
        var working = Follow("shelter honest alone chores");
        Check(working.Encounter.Patience == 5 && working.LastUtterance.emotion == "interest", "Stay watchful even at full patience");
        Check(!working.Encounter.Admitted && !working.State.GateOpenRequested && !working.State.GateOpen, "Opened before the deal");
        working.Drain(new GatekeeperPlayerInput(GatekeeperInputKind.Idle));
        Check(working.LastLine.EndsWith("Early wood duty, out at dawn, no funny business. Deal?"), "Changed the shelter deal");
        working.Choose("cheek");
        Check(working.Encounter.Outcome == GatekeeperOutcome.Liked && working.State.GateOpen
            && working.LastUtterance.emotion == "interest" && working.LastUtterance.delivery == "", "Smirk carried over into the gate greeting");
        working.Choose("enter");
        var bed = Follow("shelter honest alone chores plain enter");
        foreach (var stay in new[] { working, bed })
            Check(stay.Prompt.EndDetail?.Contains("No trouble, early wood duty, then out at dawn.") == true,
                "The shelter terms changed on entry");
        var counsel = Follow("trade");
        foreach (var answer in new[] { "trade fancy", "trade wall" })
        {
            var reply = Follow(answer);
            var line = reply.LastUtterance;
            var node = tree.Find(reply.Prompt.NightNode);
            var question = answer == "trade wall" ? node.reask : node.ask;
            bool setback = answer == "trade fancy";
            Check(line.id == node.id && line.beats?.Count == 2 && line.beats[0].emotion == (setback ? "menace" : "interest")
                && line.beats[1].emotion == (setback ? "suspicion" : "interest")
                && line.text.Substring(line.beats[1].start) == question, "Question timing lost after " + answer);
            foreach (var kind in new[] { GatekeeperInputKind.Idle, GatekeeperInputKind.Unclear })
            {
                reply.Drain(new GatekeeperPlayerInput(kind));
                Check(reply.LastUtterance.beats[1].emotion == line.beats[1].emotion, $"{kind} changed the question's expression after {answer}");
            }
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

        var (reminders, clarifications) = Conversation(scenario, tree, samples);
        return new { checkpoints = reached.Count, states = memo.Count, threats, admittedThreats, maxTurns = longest.Length, longest, reminders, clarifications };
    }

    static void CheckTakes(GatekeeperScenario scenario)
    {
        // Inspect the verdict before Drain advances to the separate gate-open greeting.
        GatekeeperScenario.Line Expect(string path, string text, int maxPauseMs = 0)
        {
            var ids = path.Split(' ');
            var play = new Play(scenario, ids.Take(ids.Length - 1));
            int index = play.Prompt.Choices.Select(c => c.target).ToList().IndexOf(ids.Last());
            Check(index >= 0, "Missing choice on " + path);
            var line = play.Say(new GatekeeperPlayerInput(GatekeeperInputKind.Choice, choice: index));
            Check(line.text == text && line.maxPauseMs == maxPauseMs, $"Unexpected take on {path}: {line.text} ({line.maxPauseMs} ms)");
            return line;
        }

        Expect("passing plain plain", "Travelling light, eh? Less to steal, less to hide. So what's up north that's worth my trouble?");
        Expect("shelter honest shadow", "Hah, sensible shadow. Well, nothing's free in this camp, so what'll you do for your bed?");
        Expect("coin", "Put that away, you can't buy your way past me. What brings you here at this hour?", 220);
        Expect("passing plain plain plain plain", "Hmph, all right then. Follow the watchman and keep to the path till you're out the north gate.");
        Expect("threaten", "You come to my gate and threaten my camp? You're done here!", 220);

        Expect("passing plain blisters", "Hah. Blisters, we have. And what's north that's worth my trouble?");
        var shelter = Expect("shelter", "This is a war camp. What's wrong with sleeping out by the road?");
        Check(shelter.beats[0].delivery == NightWatchPerformance.Shelter && shelter.beats[1].delivery == "",
            "Only the reply to the request for shelter gets the head tilt");
        var charity = Expect("shelter honest", "Oh, you think this is a charity? Is anyone with you?");
        Check(charity.beats[0].delivery == NightWatchPerformance.Incredulous && charity.beats[1].emotion == "suspicion"
            && charity.beats[1].delivery == "", "Raise one brow, then scrutinize the answer");
        var alone = Expect("shelter honest alone", "Then you'll earn that bed. What work can you do?");
        Check(alone.delivery == "" && alone.emotion == "interest", "Honesty alone should not earn a nod");
        var work = Expect("shelter honest alone chores", "All right, you can stay. I'll wake you early for wood duty. You're out at dawn. No funny business. Do we have a deal?");
        Check(work.beats[0].delivery == NightWatchPerformance.Approval && work.beats[1].delivery == "", "Nod once on accepting work");
        Expect("shelter honest alone chores plain", "Get some sleep, then. I'll wake you before dawn to chop wood, and after that you're out.");
        var joke = Expect("shelter honest alone chores cheek", "Hah. I've heard worse. Sleep by my fire. Wood duty early, then out at dawn.");
        Check(joke.delivery == NightWatchPerformance.Smirk, "Missed the snoring joke");
        float Smile(float t) => NightWatchPerformance.SmirkWeight(t);
        Check(Smile(0) == 0 && Smile(.1f) == 0 && Smile(.11f) > 0 && Smile(.17f) < Smile(.25f)
            && Smile(.25f) == 1 && Smile(.35f) == 1 && Smile(.45f) < Smile(.35f) && Smile(.59f) > 0
            && Smile(.6f) == 0 && Smile(4) == 0, "Smirk must rise and fall within half a second");
        Expect("coin shelter lost shadow", "Don't get clever with me, stray. Nothing's free in this camp. What do you do for your bed?");
        Expect("coin coin", "I said put it away. You don't listen. Your business at this hour?");
        Expect("wall coin", "Thought better of you. My watch isn't for sale. Your business at this hour?");
        Expect("wall wall wall coin", "Put it away. Buying past the watch makes you look worse. Your business at this hour?");
        Expect("trade coin", "You don't buy past a night watch. Put it away. The pack, what's in it?");
        Expect("passing plain plain plain cheek", "Hah. Warm your feet by my fire first, if you like. The watchman stays with you, then takes you through.");
    }

    // Waiting, unsure answers and the player's wording at every question (docs/night-watch.md#waiting). The controller's
    // half (the clock, holds, leaving reminders out of the history) is covered by the Editor confirmation.
    static (int reminders, int clarifications) Conversation(GatekeeperScenario scenario, NightWatchTree tree, Dictionary<string, string[]> samples)
    {
        var schedule = NightWatchLineSource.ReminderSeconds;
        Check(schedule.SequenceEqual(new float[] { 20, 60 }), "Reminders are due 20 s and 60 s into a wait");
        // Both times count from the hand-back: the first reminder's playback never restarts the clock.
        Check(GatekeeperIdleReminders.Due(schedule, 0, 19.9f) == -1 && GatekeeperIdleReminders.Due(schedule, 0, 20) == 0
            && GatekeeperIdleReminders.Due(schedule, 1, 24) == -1 && GatekeeperIdleReminders.Due(schedule, 1, 59.9f) == -1
            && GatekeeperIdleReminders.Due(schedule, 1, 60) == 1 && GatekeeperIdleReminders.Due(schedule, 2, 3600) == -1,
            "Reminders due at the wrong time");
        Check(GatekeeperIdleReminders.Due(schedule, 0, 65) == 1 && GatekeeperIdleReminders.Due(null, 0, 3600) == -1,
            "A late check should give only the latest reminder due, and none without a schedule");
        Check(GatekeeperIdleReminders.Next(schedule, 0) == 20 && GatekeeperIdleReminders.Next(schedule, 1) == 60
            && GatekeeperIdleReminders.Next(schedule, 2) == -1 && GatekeeperIdleReminders.Next(null, 0) == -1, "Wrong next reminder time");

        int reminders = 0, clarifications = 0;
        const string unsure = "And the cook does nothing.";
        foreach (var question in tree.nodes)
        {
            Check(samples.TryGetValue(question.id, out var route), "No route to " + question.id);
            string asked = question.Question;
            string Lead(GatekeeperScenario.Line line, string kind)
            {
                Check(line.id == question.id && line.text.EndsWith(" " + asked, StringComparison.Ordinal), $"{kind} at {question.id} should end with its question: {line.text}");
                Check(line.beats?.Count == 2 && line.beats[1].start == line.text.Length - asked.Length, $"Question timing lost in a {kind} at {question.id}");
                return line.text.Substring(0, line.text.Length - asked.Length - 1);
            }

            // The first and the second reminder, in the same waiting period.
            var waiting = new Play(scenario, route);
            int patience = waiting.Encounter.Patience, turns = waiting.Encounter.Turns, said = waiting.History.Count;
            string targets = waiting.Targets;
            for (int which = 0; which < schedule.Count; which++)
            {
                var p = waiting.Prompt;
                Check(p.NightNode == question.id && p.IdleSeconds == 0 && ReferenceEquals(p.IdleReminders, schedule) && p.TauntKeepsChoices,
                    "Missing reminder schedule at " + question.id);
                var shown = p.Choices;
                var line = waiting.Say(new GatekeeperPlayerInput(GatekeeperInputKind.Idle, reminder: which));
                var leads = which == 0 ? tree.lines.reminder_first : tree.lines.reminder_second;
                Check(leads.Contains(Lead(line, "reminder")), $"Reminder {which + 1} at {question.id} has the wrong lead: {line.text}");
                Check(waiting.Prompt.Choices == shown && waiting.Prompt.TauntKeepsChoices && waiting.Prompt.IsReaction
                    && waiting.Prompt.NightAdvice == null && !waiting.Prompt.NightLesson, "A reminder replaced the buttons at " + question.id);
                waiting.Drain(new GatekeeperPlayerInput(GatekeeperInputKind.Continue));
                Check(waiting.Prompt.NightNode == question.id && waiting.Targets == targets && waiting.Encounter.Patience == patience
                    && waiting.Encounter.Turns == turns && waiting.History.Count == said, "A reminder cost patience, a turn or a history entry at " + question.id);
                reminders++;
            }

            // An unsure spoken answer: a generic lead, then this question, as a protected reaction at no cost.
            var unclear = new Play(scenario, route);
            var reply = unclear.Say(new GatekeeperPlayerInput(GatekeeperInputKind.Unclear, unsure));
            Check(tree.lines.clarify.Contains(Lead(reply, "clarification")), $"Clarification at {question.id} has the wrong lead: {reply.text}");
            Check(unclear.Prompt.ProtectedReaction && unclear.Prompt.IsReaction && !unclear.Prompt.CanInterrupt, "Clarification is not a protected reaction at " + question.id);
            unclear.Drain(new GatekeeperPlayerInput(GatekeeperInputKind.Continue));
            Check(unclear.Prompt.NightNode == question.id && unclear.Targets == targets && unclear.Encounter.Patience == patience
                && unclear.Encounter.Turns == turns && unclear.History.Count == said + 1 && unclear.History.Last() == "Player: " + unsure,
                "Clarification changed progress or lost the player's words at " + question.id);
            clarifications++;
        }
        var terms = Follow(scenario, "trade useful toll");
        Check(terms.Prompt.NightNode == "trade.terms", "Expected the trade terms");
        terms.Say(new GatekeeperPlayerInput(GatekeeperInputKind.Unclear, unsure));
        Check(terms.LastLine == tree.lines.clarify[0] + " At the fire, and gone by dawn. Agreed?", "Unexpected clarification: " + terms.LastLine);

        // The open gate waits quietly and has no question to repeat.
        var gate = Follow(scenario, "trade useful toll agree honest");
        Check(gate.Prompt.NightNode == "threshold" && gate.Prompt.IdleReminders == null && gate.Prompt.IdleSeconds == 0, "Reminders at the open gate");
        bool refused = false;
        try { gate.Source.NextLineAsync(gate.State, new GatekeeperPlayerInput(GatekeeperInputKind.Idle, reminder: 0), CancellationToken.None).GetAwaiter().GetResult(); }
        catch (InvalidOperationException) { refused = true; }
        Check(refused, "The open gate gave a reminder");
        gate.Drain(new GatekeeperPlayerInput(GatekeeperInputKind.Unclear, unsure));
        Check(tree.lines.unclear.Contains(gate.LastLine) && gate.Encounter.Admitted && !gate.Prompt.Ended, "The open gate lost its general clarification");

        // A button picked by voice records the player's words for d1; a click records the choice's say. Both act alike.
        var spoken = Follow(scenario, "trade");
        var clicked = Follow(scenario, "trade");
        int useful = spoken.Prompt.Choices.Select(c => c.target).ToList().IndexOf("useful");
        string say = spoken.Prompt.Choices[useful].say;
        spoken.Drain(new GatekeeperPlayerInput(GatekeeperInputKind.Choice, " Rope and lamp oil, mostly. ", useful));
        clicked.Choose("useful");
        Check(spoken.History.Last() == "Player: Rope and lamp oil, mostly." && clicked.History.Last() == "Player: " + say,
            "History should keep the spoken words, or the say for a click");
        Check(spoken.Prompt.NightNode == clicked.Prompt.NightNode && spoken.Encounter.Patience == clicked.Encounter.Patience
            && spoken.Encounter.Turns == clicked.Encounter.Turns && spoken.LastLine == clicked.LastLine, "A spoken choice did not act as a click");
        return (reminders, clarifications);
    }
    static Play Follow(GatekeeperScenario scenario, string path) => new Play(scenario, path.Split(' '));
}
