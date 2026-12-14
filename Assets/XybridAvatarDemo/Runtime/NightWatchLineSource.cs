using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

// One run of the night watch. The same ordered choices drive clicks, voice and the route checker.
public sealed class NightWatchLineSource : IGatekeeperLineSource
{
    private readonly GatekeeperConversationState state;
    private GatekeeperEncounter Encounter => state.Encounter;
    private readonly NightWatchTree tree;
    private NightWatchTree.Node node;
    private readonly HashSet<string> used = new HashSet<string>();
    private int idle, unclear, rebuke;
    private string advice, adviceAgain;
    private bool lesson;
    public bool SenderIdentified { get; private set; }
    public GatekeeperPresentation Presentation { get; private set; }
    public IEnumerable<GatekeeperScenario.Line> AnticipatedLines => Array.Empty<GatekeeperScenario.Line>();

    public NightWatchLineSource(GatekeeperScenario scenario, GatekeeperConversationState state)
    {
        this.state = state;
        tree = scenario.ReadNightWatch();
        node = tree.Opening;
        Presentation = Prompt();
    }

    public Task<GatekeeperScenario.Line> NextLineAsync(GatekeeperConversationState context, GatekeeperPlayerInput input, CancellationToken cancellation)
    {
        cancellation.ThrowIfCancellationRequested();
        if (context != state) throw new ArgumentException("Wrong encounter state.");
        return Task.FromResult(Next(input));
    }

    private GatekeeperScenario.Line Next(GatekeeperPlayerInput input)
    {
        if (input.Kind == GatekeeperInputKind.Continue)
        {
            Wait();
            return null;
        }
        if (Encounter.Ending != GatekeeperEnding.None || Presentation.AwaitGate && input.Kind != GatekeeperInputKind.GateOpened)
            throw new InvalidOperationException("This checkpoint is closed.");
        advice = adviceAgain = null;
        lesson = false;
        switch (input.Kind)
        {
            case GatekeeperInputKind.Start:
                advice = tree.vesper.intro_first;
                adviceAgain = tree.vesper.intro_again;
                return Speak(node.ask, "contempt", .55f);
            case GatekeeperInputKind.GateOpened:
                if (!Presentation.AwaitGate || !state.GateOpen || !Encounter.Admitted)
                    throw new InvalidOperationException("The watch has not opened the gate.");
                advice = tree.vesper.through.For(Encounter.Outcome);
                return Speak(node.greet.For(Encounter.Outcome), "interest", .4f);
            case GatekeeperInputKind.Choice:
                var button = Presentation.Choices[input.Choice];
                state.Record("Player", button.say);
                Encounter.CountStoryTurn();
                var move = Array.Find(tree.moves, m => m.id == button.target);
                if (move != null) return Move(move);
                var option = Array.Find(node.options, o => o.id == button.target);
                if (node == tree.threshold) return AtGate(option);
                return Answer(option);
            case GatekeeperInputKind.Idle:
                // An idle line leaves the original choices live throughout playback.
                Presentation.IsReaction = true;
                Presentation.NightAdvice = Presentation.NightAdviceAgain = null;
                Presentation.NightLesson = false;
                return Line(tree.lines.idle[idle++ % tree.lines.idle.Length], "impatience", .4f);
            case GatekeeperInputKind.Interrupt:
                return Rebuke(tree.lines.interrupted);
            case GatekeeperInputKind.Neutral:
            case GatekeeperInputKind.Unclear:
            case GatekeeperInputKind.OffTopic:
            case GatekeeperInputKind.OutOfWorld:
                state.Record("Player", input.Text);
                if (input.Kind == GatekeeperInputKind.OffTopic || input.Kind == GatekeeperInputKind.OutOfWorld
                    || input.Decision?.Intent == GatekeeperDialogueIntent.Insult)
                    return Rebuke(Encounter.Patience <= 1 ? tree.lines.off_topic_last
                        : tree.lines.off_topic[rebuke++ % tree.lines.off_topic.Length]);
                if (input.Kind == GatekeeperInputKind.Neutral && input.Decision?.Scope == GatekeeperScope.InWorld)
                {
                    var snapshot = state.Snapshot();
                    var plan = GatekeeperResponsePolicy.AtCheckpoint(snapshot, input.Decision);
                    var remark = GatekeeperAuthoredReplies.Reply(snapshot, input.Decision, plan, input.Text);
                    return Speak(remark.text, remark.emotion, remark.intensity, reaction: true);
                }
                return Speak(tree.lines.unclear[unclear++ % tree.lines.unclear.Length], "interest", .4f, reaction: true);
            default:
                throw new InvalidOperationException("Night watch expects a choice.");
        }
    }

    private GatekeeperScenario.Line Answer(NightWatchTree.Option option)
    {
        if (node == tree.Opening) Encounter.CaptureBusiness(option.id, null);
        if (option.identifiesSender) SenderIdentified = true;
        if (option.verdict?.Length > 0)
        {
            // Neither a surrendered letter nor high patience vouches for an unknown sender.
            if (!string.IsNullOrEmpty(node.unidentified) && !SenderIdentified) return Refuse(node.unidentified);
            var verdict = Array.Find(option.verdict, b => b.Matches(Encounter.Patience));
            if (verdict.outcome == "Refused") return Refuse(verdict.lines[0]);
            var outcome = (GatekeeperOutcome)Enum.Parse(typeof(GatekeeperOutcome), verdict.outcome);
            Encounter.FinishStory(outcome);
            node = tree.threshold;
            if (outcome != GatekeeperOutcome.Liked) return Speak(verdict.lines[0], "reluctance", .5f);

            // The performer times eye contact and the hand-to-heart nod to this invitation only.
            // Keep the threshold checkpoint independent of the line that opens it.
            var invitation = Speak(verdict.lines[0], "amusement", .8f, "laugh");
            invitation.id = "like-invite";
            var phrases = GatekeeperSubtitleTiming.Phrases(invitation.text);
            if (phrases.Count > 1)
                invitation.beats = new List<GatekeeperScenario.PerformanceBeat>
                {
                    new GatekeeperScenario.PerformanceBeat(0, invitation.emotion, invitation.intensity, "laugh"),
                    new GatekeeperScenario.PerformanceBeat(phrases[1].start, "fondness", .85f, "")
                };
            return invitation;
        }
        var band = option.bands?.Length > 0 ? Array.Find(option.bands, b => b.Matches(Encounter.Patience)) : null;
        int delta = band?.delta ?? option.delta;
        string reply = band?.reply ?? option.reply;
        int before = Encounter.Patience;
        Encounter.ChangePatience(delta);
        if (Encounter.Patience == 0) return Refuse(reply);
        lesson = node == tree.Opening;
        node = tree.Find(option.next);
        var v = tree.vesper;
        int after = Encounter.Patience;
        // Always warn about a setback or the coming verdict. Otherwise let an unchanged mood speak for itself.
        if (lesson) advice = v.teach;
        else if (node.vesper == "feeling") advice = v.feeling.At(after);
        else if (delta < 0) advice = v.read.bad.At(after);
        else if (Math.Sign(before - 3) != Math.Sign(after - 3)) advice = v.read.good.At(after);
        return ReplyAndAsk(reply, node.ask, delta < 0 ? "irritation" : "interest", delta < 0 ? .65f : .45f);
    }

    private GatekeeperScenario.Line Move(NightWatchTree.Move move)
    {
        if (move.end == "Expelled")
        {
            CloseGate(GatekeeperEnding.Expelled);
            return Speak(tree.lines.expelled, "anger", 1f, "roar");
        }
        bool first = used.Add(move.id);
        state.RecordApproach(move.id);
        var reaction = first ? move.first.At(Encounter.Patience) : move.again;
        Encounter.ChangePatience(reaction.delta);
        if (Encounter.Patience == 0) return Refuse(reaction.reply);
        var read = tree.vesper.read;
        advice = (!first ? read.repeat : move.id == "wall" ? read.wall : move.id == "camp" ? read.camp : read.coin)
            .At(Encounter.Patience);
        return ReplyAndAsk(reaction.reply, node.reask, reaction.delta < 0 ? "annoyance" : "interest", .5f);
    }

    private GatekeeperScenario.Line ReplyAndAsk(string reply, string question, string emotion, float intensity)
    {
        var line = GatekeeperLineSources.Join(Speak(reply, emotion, intensity), Line(question, "interest", .45f));
        line.id = node.id;
        return line;
    }

    private GatekeeperScenario.Line AtGate(NightWatchTree.Option option)
    {
        if (!state.GateOpen || !Encounter.Admitted) throw new InvalidOperationException("Gate is closed.");
        if (option.end == "Entered")
        {
            if (!Encounter.EnterCamp()) throw new InvalidOperationException("Entry is no longer available.");
            var card = tree.cards.For(Encounter.Business);
            bool liked = Encounter.Outcome == GatekeeperOutcome.Liked;
            string text = liked && !string.IsNullOrEmpty(card.farewell) ? card.farewell : option.sendoff.For(Encounter.Outcome);
            return Speak(text, liked ? "fondness" : "interest", .5f);
        }
        used.Add(option.id);
        return Speak(option.reply, "interest", .45f);
    }

    private GatekeeperScenario.Line Rebuke(string text)
    {
        Encounter.ChangePatience(-1);
        if (Encounter.Patience == 0) return Refuse("I've heard enough.");
        return Speak(text, "annoyance", .6f, reaction: true);
    }

    private void CloseGate(GatekeeperEnding ending)
    {
        state.GateOpen = state.GateOpenRequested = false;
        Encounter.FinishStory(GatekeeperOutcome.Refused, ending);
    }
    private GatekeeperScenario.Line Refuse(string text)
    {
        CloseGate(GatekeeperEnding.Refused);
        advice = tree.vesper.refused;
        return Speak(text + " " + tree.lines.walk, "reluctance", .6f);
    }

    private GatekeeperPresentation Prompt() => new GatekeeperPresentation
    {
        NightNode = node.id, ShowInterruptButton = false, PointerInterrupts = false, CanInterrupt = false,
        Entering = Encounter.Ending == GatekeeperEnding.Entered, LineGapSeconds = 0
    };

    private void Wait()
    {
        Presentation = Prompt();
        Presentation.NightAdvice = advice;
        Presentation.NightAdviceAgain = adviceAgain;
        Presentation.NightLesson = lesson;
        if (Encounter.Ending != GatekeeperEnding.None)
        {
            Presentation.Ended = true;
            Presentation.EndDetail = Encounter.Ending == GatekeeperEnding.Entered ? tree.cards.For(Encounter.Business).For(Encounter.Outcome)
                : Encounter.Ending == GatekeeperEnding.Expelled ? tree.cards.Expelled : tree.cards.Refused;
            return;
        }
        if (Encounter.Admitted && !state.GateOpen)
        {
            state.GateOpenRequested = Presentation.AwaitGate = true;
            return;
        }
        var choices = node.options.Where(o => !o.once || !used.Contains(o.id)).Select(o => o.Button()).ToList();
        foreach (var move in tree.moves)
            if (node == tree.threshold ? move.end == "Expelled" : node.Allows(move)) choices.Add(move.Button());
        Presentation.Choices = choices.AsReadOnly();
        Presentation.TauntKeepsChoices = true;
        if (node == tree.threshold) Presentation.IdleSeconds = 0;
    }

    private GatekeeperScenario.Line Speak(string text, string emotion, float intensity, string delivery = "", bool reaction = false)
    {
        Presentation = Prompt();
        Presentation.ProtectedReaction = Presentation.IsReaction = reaction;
        Presentation.CanInterrupt = Presentation.ShowInterruptButton = !reaction && Encounter.Outcome == GatekeeperOutcome.Playing;
        return Line(text, emotion, intensity, delivery);
    }
    private GatekeeperScenario.Line Line(string text, string emotion, float intensity, string delivery = "") =>
        new GatekeeperScenario.Line { id = node.id, text = text, emotion = emotion, intensity = intensity,
            delivery = delivery, ends_scene = Encounter.Ending != GatekeeperEnding.None };
}
