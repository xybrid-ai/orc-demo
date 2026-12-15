using System;
using System.Collections.Generic;
using System.Linq;

// JSON shared by the scene and /choose. Option IDs are local to a question.
// JsonUtility doesn't support dictionaries, so the small fixed sets have named fields.
[Serializable]
public sealed class NightWatchTree
{
    public string start;
    public Node[] nodes;
    public Node threshold;
    public Move[] moves;
    public Lines lines;
    public Cards cards;
    public Advice vesper;
    public Node Opening => Find(start);
    public Node Find(string id) => Array.Find(nodes, n => n.id == id);

    // A subtitle wraps to at most two lines at this length.
    public const int MaxLine = 135;
    [Serializable] public sealed class Lines
    {
        public string walk, expelled, interrupted, off_topic_last;
        public int expelledMaxPauseMs;
        // Leads spoken before a question's Question: the first and the second idle reminder, and the follow-up to an
        // unclear answer. Each must fit any question. unclear is for the open gate, which has no question to repeat.
        public string[] reminder_first, reminder_second, clarify, off_topic, unclear;
    }
    [Serializable] public sealed class Node
    {
        public string id, ask, reask, unidentified, vesper;
        public string[] moves_off;
        public Option[] options;
        public Welcome greet;
        public bool Allows(Move move) => moves_off == null || !Array.Exists(moves_off, id => id == move.id);
        // What a reminder or clarification asks again: the short re-ask, else the full question; null at the open gate.
        public string Question => string.IsNullOrWhiteSpace(reask) ? ask : reask;
    }
    [Serializable] public class Choice
    {
        public string id, label, say, end;
        public GatekeeperChoice Button() => new GatekeeperChoice(label, say, id);
    }
    [Serializable] public sealed class Option : Choice
    {
        // A question on an option or its selected band replaces the destination ask for this turn only.
        public string next, reply, question;
        public int delta;
        public bool identifiesSender, once;
        public Band[] bands, verdict;
        public Welcome sendoff;
    }
    [Serializable] public class Reaction
    {
        public string reply;
        public int delta;
        public OpeningTurn opening;
    }
    [Serializable] public sealed class OpeningTurn
    {
        public string reply, question;
        public int maxPauseMs;
    }
    [Serializable] public sealed class Band : Reaction
    {
        public int min, max;
        public string outcome, question;
        public string[] lines;
        public bool Matches(int patience) => min <= patience && patience <= max;
    }
    [Serializable] public sealed class Move : Choice
    {
        public Reactions first;
        public Reaction again;
    }
    [Serializable] public sealed class Reactions
    {
        public Reaction sour, level, warm;
        public Reaction At(int patience) => patience < 3 ? sour : patience == 3 ? level : warm;
    }
    [Serializable] public sealed class Welcome
    {
        public string Passed, Liked, farewell;
        public string For(GatekeeperOutcome outcome) => outcome == GatekeeperOutcome.Liked ? Liked : Passed;
    }
    [Serializable] public sealed class Cards
    {
        public string Expelled, Refused;
        public Welcome trade, work, shelter, message, passing;
        public Welcome For(string business) => business switch
        {
            "trade" => trade, "work" => work, "shelter" => shelter, "message" => message, "passing" => passing,
            _ => throw new InvalidOperationException("No entry card for " + business)
        };
    }
    [Serializable] public sealed class Advice
    {
        public string approach_first, approach_again, intro_first, intro_again, teach, refused, defeat_first, defeat_again;
        public Welcome through;
        public Comment feeling;
        public Comments read;
    }
    [Serializable] public sealed class Comment
    {
        public string sour, level, warm;
        public string At(int patience) => patience < 3 ? sour : patience == 3 ? level : warm;
    }
    [Serializable] public sealed class Comments
    {
        public Comment good, bad, flat, wall, camp, coin, repeat;
    }

    public void Validate()
    {
        if (Opening == null || Opening.options.Length != 5 || threshold.id != "threshold"
            || !moves.Any(m => m.id == "threaten" && m.end == "Expelled"))
            throw new InvalidOperationException("Missing business choices, admission or threat.");
        if (!Filled(lines?.reminder_first) || !Filled(lines.reminder_second) || !Filled(lines.clarify) || !Filled(lines.off_topic) || !Filled(lines.unclear))
            throw new InvalidOperationException("Missing reminder, clarification, rebuke or unclear lines.");
        var ids = new HashSet<string>();
        foreach (var node in nodes.Append(threshold))
        {
            if (!ids.Add(node.id) || node.options.Length == 0 || node != threshold && string.IsNullOrWhiteSpace(node.ask))
                throw new InvalidOperationException("Missing or duplicate question " + node.id);
            // A reminder or clarification is one subtitle: a lead joined to this question.
            if (node != threshold)
                foreach (string lead in lines.reminder_first.Concat(lines.reminder_second).Concat(lines.clarify))
                    if (lead.Length + 1 + node.Question.Length > MaxLine)
                        throw new InvalidOperationException("Too long for one subtitle at " + node.id + ": " + lead);
            var targets = new HashSet<string>();
            foreach (var move in moves)
                if (!targets.Add(move.id)) throw new InvalidOperationException("Duplicate move " + move.id);
            foreach (var option in node.options)
            {
                if (!targets.Add(option.id) || string.IsNullOrWhiteSpace(option.label) || string.IsNullOrWhiteSpace(option.say))
                    throw new InvalidOperationException("Invalid choice at " + node.id);
                if (node == threshold) continue;
                if (option.verdict?.Length > 0) CheckBands(option.verdict, node.id);
                else
                {
                    if (Find(option.next) == null) throw new InvalidOperationException("Missing destination at " + node.id);
                    if (option.bands?.Length > 0) CheckBands(option.bands, node.id);
                }
            }
        }
    }
    private static bool Filled(string[] pool) => pool != null && pool.Length > 0 && pool.All(line => !string.IsNullOrWhiteSpace(line));
    private static void CheckBands(Band[] bands, string node)
    {
        for (int p = 0; p <= 5; p++)
            if (bands.Count(b => b.Matches(p)) != 1)
                throw new InvalidOperationException("Expected one response at " + node + " for patience " + p);
    }
}
