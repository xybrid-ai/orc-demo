using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.RegularExpressions;

// Words spoken at Trola's choice buttons become a click, a neutral remark, a rebuke or a free clarification.
// d1 reads them through POST /choose. The night watch returns to buttons on service failure.
public enum SpokenChoiceKind { Choose, OffTopic, OutOfWorld, Unclear, Neutral }
public sealed class SpokenChoice
{
    public SpokenChoiceKind Kind;
    public int Index = -1; // The button, in screen order, when Kind is Choose.
    public string Detail = ""; // F4: labels, confidences and where they came from.
    public GatekeeperDecision Decision; // Closed labels only; never effects or generated text.
    // The controller owns acknowledgement and ChooseSpoken for actual choices. Non-choice answers carry this input
    // through to the source so neutral wording keeps its classification instead of being reclassified or discarded.
    public GatekeeperPlayerInput ToInput(string words)
    {
        if (Kind == SpokenChoiceKind.Choose) throw new InvalidOperationException("A recognized choice uses ChooseSpoken after acknowledgement.");
        var kind = Kind == SpokenChoiceKind.Neutral ? GatekeeperInputKind.Neutral
            : Kind == SpokenChoiceKind.OffTopic ? GatekeeperInputKind.OffTopic
            : Kind == SpokenChoiceKind.OutOfWorld ? GatekeeperInputKind.OutOfWorld : GatekeeperInputKind.Unclear;
        return new GatekeeperPlayerInput(kind, words, decision: Decision);
    }
}
public static class GatekeeperSpokenChoice
{
    // A button needs .6, or .8 when it costs two patience or more (Threaten, Demand the gate: the latter ends the encounter).
    public const float Bar = .6f, CostlyBar = .8f, ScopeBar = .5f;
    private const RegexOptions Options = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;

    // A high d1 score alone cannot revoke admission. Match a whole direct assertion so quoted, negated,
    // hypothetical and reported threats cannot trigger defeat just by containing the same words.
    private const string ThreatCondition = @"if you (?:stop me|refuse|stand in my way|(?:don't|do not) (?:open the gate|let me (?:in|through|pass)))";
    private static readonly Regex DirectThreat = new Regex(
        @"^(?:threaten(?: him| trola)?|i threaten (?:you|trola)|"
        + @"(?:(?:open (?:up|the gate|it)|let me (?:in|through|pass)|stand aside|move)(?: (?:trola|troll))? or "
        + @"|" + ThreatCondition + @" )?"
        + @"(?:i'll|i will|i'm going to|i am going to) "
        + @"(?:(?:kill|hurt|attack|hit|fight|strike|crush|destroy) (?:you|trola|your watch|your guards|the guards|everyone here)"
        + @"|put you in the ground(?: and your watch with you)?|open it through you"
        + @"|(?:burn|break|smash|tear|knock|kick)(?: down)? (?:the|your|this) (?:gate|wall|camp)(?: down| to the ground)?"
        + @"|force (?:entry|my way (?:in|inside|through))|fight my way (?:in|inside|through))"
        + @"(?: " + ThreatCondition + @")?)(?: now)?[.!]?$", Options);

    private static bool ExplicitThreat(string words) => !string.IsNullOrWhiteSpace(words) && words.Length <= 240
        && DirectThreat.IsMatch(Regex.Replace(words.Trim().Replace('’', '\''), @"[,\s]+", " "));

    private static bool Confident(float score, float minimum) => score >= minimum && score <= 1;
    private static bool InWorld(GatekeeperDecisionClient.ChoiceReply reply) =>
        reply.scope == "in_world" && Confident(reply.scope_confidence, ScopeBar);

    // The night watch shares legacy remarks, but has no keyword fallback or label-based node lookup.
    public static SpokenChoice FromNightD1(GatekeeperDecisionClient.ChoiceReply reply, string[] targets, double milliseconds, string message) =>
        FromD1(reply, null, targets, milliseconds, message, night: true);

    // Legacy reckoning still permits the literal button name. An ordinary demand to open up is insufficient.
    private static bool LegacyCostly(string target, string words) => ExplicitThreat(words)
        || target == "expelled" && Regex.IsMatch(words ?? "", @"^\s*demand the gate[.!]?\s*$", Options);

    // The story node whose choices are exactly the buttons on screen, with its targets in screen order; null when nothing
    // matches (no buttons, or a source other than the authored story), and then nothing is spoken to Trola's buttons.
    public static GatekeeperStory.Node Checkpoint(GatekeeperStory.Document story, IReadOnlyList<GatekeeperChoice> shown, out string[] targets)
    {
        targets = null;
        if (story == null || story.nodes == null || shown == null || shown.Count == 0) return null;
        var labels = new List<string>();
        foreach (var choice in shown) labels.Add(choice?.label ?? "");
        string id = new SpiritAdvisor(story, null).NodeFor(labels);
        var node = string.IsNullOrEmpty(id) ? null : story.nodes.Find(n => n != null && n.id == id);
        if (node == null) return null;
        var found = new string[labels.Count];
        for (int i = 0; i < labels.Count; i++)
        {
            string label = labels[i];
            var choice = node.choices.Find(c => c != null && c.label == label);
            if (choice == null) return null;
            found[i] = choice.target;
        }
        targets = found;
        return node;
    }

    // Order matters: an unrelated task or role override is always a rebuke; then a confident button; then a confident
    // in-world "none" classified as a remark or an insult; anything uncertain asks again for free.
    public static SpokenChoice FromD1(GatekeeperDecisionClient.ChoiceReply reply, GatekeeperStory.Node node, string[] targets, double milliseconds,
        string message = null, bool night = false)
    {
        if (reply == null) return new SpokenChoice { Kind = SpokenChoiceKind.Unclear, Detail = "d1 returned nothing" };
        string detail = Describe(reply, milliseconds);
        if ((reply.scope == "out_of_world" || reply.scope == "role_override") && Confident(reply.scope_confidence, ScopeBar))
            return new SpokenChoice { Kind = SpokenChoiceKind.OutOfWorld, Detail = detail };
        int index = targets == null || string.IsNullOrEmpty(reply.choice) ? -1 : Array.IndexOf(targets, reply.choice);
        if (index >= 0)
        {
            bool threat = reply.choice == "threaten", entry = reply.choice == "enter";
            bool costly = night ? threat || entry : Costly(node, targets[index]);
            if (costly && (!InWorld(reply) || (night
                ? (threat ? !ExplicitThreat(message) : !GatekeeperEntry.MayEnter(message))
                : !LegacyCostly(targets[index], message))))
                return new SpokenChoice { Kind = SpokenChoiceKind.Unclear, Detail = detail + " (unconfirmed)" };
            float bar = costly ? CostlyBar : Bar;
            return Confident(reply.choice_confidence, bar) ? new SpokenChoice { Kind = SpokenChoiceKind.Choose, Index = index, Detail = detail }
                : new SpokenChoice { Kind = SpokenChoiceKind.Unclear, Detail = detail + " (under " + P(bar) + ")" };
        }
        if (reply.choice == "none" && Confident(reply.choice_confidence, Bar) && InWorld(reply))
        {
            var decision = GatekeeperDecisionClient.MapChoice(reply, message, milliseconds);
            detail += " / " + decision.Detail;
            if (decision.Scope != GatekeeperScope.InWorld)
                return night || message == null ? new SpokenChoice { Kind = SpokenChoiceKind.Unclear, Detail = detail }
                    : FromKeywords(message, node, targets, detail);
            if (reply.intent_confidence < Bar)
                return new SpokenChoice { Kind = SpokenChoiceKind.Unclear, Detail = detail + " (uncertain remark)" };
            // Topic uncertainty cannot excuse an otherwise clear insult. It only limits neutral wording specificity.
            if (decision.Intent == GatekeeperDialogueIntent.Insult)
                return new SpokenChoice { Kind = SpokenChoiceKind.OffTopic, Decision = decision, Detail = detail };
            if (reply.topic_confidence < Bar)
                return new SpokenChoice { Kind = SpokenChoiceKind.Unclear, Detail = detail + " (uncertain topic)" };
            // A confident "none" with no recognized intent or topic still needs a clearer answer.
            if (night && decision.Intent == GatekeeperDialogueIntent.Other && decision.Topic == GatekeeperTopic.Other)
                return new SpokenChoice { Kind = SpokenChoiceKind.Unclear, Detail = detail + " (no matching answer)" };
            // A barely-positive fact slot must not assert a remembered fact. All effects stay in checkpoint policy.
            foreach (float probability in reply.fact_probabilities)
                if (probability >= .5f && probability < Bar)
                    return new SpokenChoice { Kind = SpokenChoiceKind.Unclear, Detail = detail + " (uncertain fact)" };
            return new SpokenChoice { Kind = SpokenChoiceKind.Neutral, Decision = decision, Detail = detail };
        }
        return new SpokenChoice { Kind = SpokenChoiceKind.Unclear, Detail = detail };
    }

    // Legacy fallback uses Vesper's keyword reading with the same veto on costly actions as d1.
    public static SpokenChoice FromKeywords(string text, GatekeeperStory.Node node, string[] targets, string why)
    {
        var stage = node != null && node.id == SpiritAdvisor.ReckoningNode ? SpiritStage.Reckoning : SpiritStage.Hub;
        var plan = SpiritKeywords.Interpret(text, stage).Plan;
        string target = SpiritAdvisor.TargetFor(plan, stage);
        int index = targets == null || target == null ? -1 : Array.IndexOf(targets, target);
        if (index >= 0 && Costly(node, target) && !LegacyCostly(target, text)) index = -1;
        string detail = "keywords " + (plan == SpiritPlan.None ? "none" : plan.ToString()) + (index < 0 && plan != SpiritPlan.None ? " (not a button here)" : "")
            + (string.IsNullOrEmpty(why) ? "" : "; " + why);
        return index >= 0 ? new SpokenChoice { Kind = SpokenChoiceKind.Choose, Index = index, Detail = detail }
            : new SpokenChoice { Kind = SpokenChoiceKind.Unclear, Detail = detail };
    }

    private static bool Costly(GatekeeperStory.Node node, string target)
    {
        var choice = node?.choices?.Find(c => c != null && c.target == target);
        return choice != null && choice.patience_delta <= -2;
    }
    private static string Describe(GatekeeperDecisionClient.ChoiceReply reply, double milliseconds) =>
        "d1 " + reply.choice + " " + P(reply.choice_confidence) + RunnerUp(reply) + " / " + reply.scope + " " + P(reply.scope_confidence)
        + ", " + milliseconds.ToString("0", CultureInfo.InvariantCulture) + " ms";
    private static string RunnerUp(GatekeeperDecisionClient.ChoiceReply reply)
    {
        if (reply.options == null || reply.probabilities == null || reply.options.Length != reply.probabilities.Length) return "";
        int next = -1;
        for (int i = 0; i < reply.options.Length; i++)
            if (reply.options[i] != reply.choice && (next < 0 || reply.probabilities[i] > reply.probabilities[next])) next = i;
        return next < 0 ? "" : " (next " + reply.options[next] + " " + P(reply.probabilities[next]) + ")";
    }
    private static string P(float value) => value.ToString("0.00", CultureInfo.InvariantCulture);
}
