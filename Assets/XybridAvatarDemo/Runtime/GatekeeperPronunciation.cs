using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using UnityEngine;

// For Macs that cannot launch the Intel Rhubarb executable. Its bundled CMU dictionary
// supplies the phones. Word boundaries follow the recorded speech, phone lengths are estimates.
// Runs only on the analysis worker, using the same cue format and clock as Rhubarb.
internal static class GatekeeperPronunciation
{
    private static readonly object gate = new object();
    private static string loadedPath;
    private static Dictionary<string, string> entries;

    private static Dictionary<string, string> DictionaryAt(string path, CancellationToken token)
    {
        lock (gate)
        {
            if (loadedPath == path) return entries;
            var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (string line in File.ReadLines(path))
            {
                token.ThrowIfCancellationRequested();
                int space = line.IndexOf(' ');
                if (space > 0 && line[space - 1] != ')') result[line.Substring(0, space)] = line.Substring(space + 1);
            }
            entries = result; loadedPath = path;
            return result;
        }
    }

    private static string Shape(string phone) => phone switch
    {
        "M" or "B" or "P" => "A",
        "F" or "V" => "G",
        "L" => "H",
        "W" or "UW" or "UH" => "F",
        "AO" or "OW" or "OY" or "AW" or "ER" or "R" => "E",
        "AA" or "AE" or "AY" => "D",
        "AH" or "EH" or "EY" or "IH" or "IY" => "C",
        _ => "B"
    };

    // Unlisted names still need closures and vowels.
    private static string Letter(char c) => char.ToLowerInvariant(c) switch
    {
        'b' or 'p' or 'm' => "A", 'f' or 'v' => "G", 'l' => "H", 'w' or 'u' => "F",
        'o' => "E", 'a' or 'e' or 'i' or 'y' => "C", _ => "B"
    };

    public static string Estimate(string executable, string text, byte[] pcm, int rate, CancellationToken token)
    {
        var lexicon = DictionaryAt(Path.Combine(Path.GetDirectoryName(executable), "res", "sphinx", "cmudict-en-us.dict"), token);
        var cues = new List<XybridAvatarPlayer.Cue>();
        void Add(string shape, int start, int end)
        {
            if (end <= start) return;
            float from = start / (float)rate, to = end / (float)rate;
            var last = cues.Count > 0 ? cues[cues.Count - 1] : null;
            if (last != null && last.value == shape && last.end == from) last.end = to;
            else cues.Add(new XybridAvatarPlayer.Cue { value = shape, start = from, end = to });
        }
        int cursor = 0;
        var shapes = new List<string>();
        foreach (var span in GatekeeperSubtitleTiming.SpokenWords(text, pcm, rate))
        {
            token.ThrowIfCancellationRequested();
            shapes.Clear();
            if (lexicon.TryGetValue(span.word.Replace('’', '\''), out string phones))
                foreach (string phone in phones.Split(' ')) shapes.Add(Shape(phone));
            else foreach (char c in span.word) shapes.Add(Letter(c));

            // Lead the sound by half the avatar's 40 ms blend. Give vowels more of each word.
            int from = Math.Max(cursor, span.start - rate / 50);
            Add("X", cursor, from);
            cursor = from;
            int total = 0, used = 0;
            int Weight(string shape) => shape == "C" || shape == "D" || shape == "E" || shape == "F" ? 2 : 1;
            foreach (var shape in shapes) total += Weight(shape);
            int length = Math.Max(1, span.end - rate / 50 - from);
            foreach (var shape in shapes)
            {
                used += Weight(shape);
                int to = from + (int)((long)length * used / total);
                Add(shape, cursor, to);
                cursor = to;
            }
        }
        if (cues.Count == 0) return null;
        Add("X", cursor, pcm.Length / 2);
        return JsonUtility.ToJson(new XybridAvatarPlayer.CueFile { mouthCues = cues.ToArray() });
    }
}
