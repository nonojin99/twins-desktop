using System.Text;
using System.Text.RegularExpressions;

namespace Twins.Core;

/// <summary>대사 한 줄. 누가(말하는 아이)는 서아·서준 같은 이름이거나 "가"(먼저 말하는 아이)·"나"(대답하는 아이)다.</summary>
public readonly record struct Line(string Who, string Text);

/// <summary>
/// 대사.txt를 읽어 둔 것. 잘못 적은 줄은 건너뛰고 Problems에 남긴다.
/// 빠진 상황이나 이름은 앱 안에 들어 있는 기본 대사로 채우므로 파일이 어떻게 되어 있어도 앱은 돈다.
/// </summary>
public sealed class Lines
{
    private const string SetupSection = "둥이";

    private readonly Dictionary<string, List<List<Line>>> _talks = new();
    private readonly Dictionary<string, string[]> _calls = new();
    private readonly List<string> _problems = new();

    private Lines()
    {
    }

    public static string BuiltInText
    {
        get
        {
            using Stream stream = typeof(Lines).Assembly.GetManifestResourceStream("lines.txt")!;
            using var reader = new StreamReader(stream, Encoding.UTF8);
            return reader.ReadToEnd();
        }
    }

    public static Lines BuiltIn { get; } = ParseOnly(BuiltInText);

    public string PigtailsName { get; private set; } = string.Empty;

    public string BangsName { get; private set; } = string.Empty;

    public IReadOnlyList<string> Problems => _problems;

    public IEnumerable<string> Sections => _talks.Keys;

    public static Lines Parse(string text)
    {
        Lines lines = ParseOnly(text);
        foreach (string section in lines._talks.Keys.Where(s => !BuiltIn._talks.ContainsKey(s)))
        {
            lines._problems.Add($"[{section}]: 앱이 모르는 상황이에요");
        }

        if (lines._calls.Count != 2 || !lines._calls.ContainsKey(lines.PigtailsName))
        {
            lines._problems.Add("[둥이] 의 이름을 읽지 못해서 기본 이름을 써요");
            lines._calls.Clear();
            foreach ((string name, string[] calls) in BuiltIn._calls)
            {
                lines._calls[name] = calls;
            }

            lines.PigtailsName = BuiltIn.PigtailsName;
        }

        lines.BangsName = lines._calls.Keys.First(n => n != lines.PigtailsName);
        foreach (string who in lines._talks.Values.SelectMany(t => t).SelectMany(t => t).Select(l => l.Who).Distinct())
        {
            if (who is not ("가" or "나") && !lines._calls.ContainsKey(who))
            {
                lines._problems.Add($"\"{who}\"는 [둥이]에 없는 이름이라 그 대화는 하지 않아요");
            }
        }

        return lines;
    }

    /// <summary>상황에 맞는 대화 하나를 고른다. firstName은 먼저 말해야 하는 아이다.</summary>
    public IReadOnlyList<Line> Pick(string section, string firstName, Random rng)
    {
        string otherName = firstName == PigtailsName ? BangsName : PigtailsName;
        List<List<Line>> fitting = Fitting(this);
        if (fitting.Count == 0)
        {
            fitting = Fitting(BuiltIn);
        }

        if (fitting.Count == 0)
        {
            return Array.Empty<Line>();
        }

        return fitting[rng.Next(fitting.Count)].Select(line =>
        {
            string who = line.Who switch { "가" => firstName, "나" => otherName, _ => line.Who };
            string[] calls = _calls[who == firstName ? otherName : firstName];
            return new Line(who, line.Text.Replace("{부름}", calls[rng.Next(calls.Length)]));
        }).ToList();

        List<List<Line>> Fitting(Lines from) =>
            from._talks.TryGetValue(section, out List<List<Line>>? talks)
                ? talks.Where(t => t[0].Who == "가" || t[0].Who == firstName)
                    .Where(t => t.All(l => l.Who is "가" or "나" || _calls.ContainsKey(l.Who)))
                    .ToList()
                : new List<List<Line>>();
    }

    private static Lines ParseOnly(string text)
    {
        var lines = new Lines();
        string section = string.Empty;
        List<Line>? talk = null;
        string[] rows = text.Split('\n');

        for (int i = 0; i < rows.Length; i++)
        {
            string row = rows[i].Trim().TrimStart('\uFEFF');
            if (row.StartsWith('#'))
            {
                continue;
            }

            if (row.Length == 0)
            {
                talk = null;
                continue;
            }

            if (row.StartsWith('[') && row.EndsWith(']'))
            {
                section = row[1..^1].Trim();
                talk = null;
                if (section != SetupSection)
                {
                    lines._talks.TryAdd(section, new List<List<Line>>());
                }

                continue;
            }

            if (section == SetupSection ? lines.ReadSetup(row) : lines.ReadLine(section, row, ref talk))
            {
                continue;
            }

            lines._problems.Add($"{i + 1}번째 줄을 건너뛰었어요: {row}");
        }

        return lines;
    }

    private bool ReadSetup(string row)
    {
        string[] parts = row.Split('=', 2, StringSplitOptions.TrimEntries);
        if (parts.Length != 2 || parts[1].Length == 0)
        {
            return false;
        }

        if (parts[0] == "양갈래")
        {
            PigtailsName = parts[1];
            return true;
        }

        Match match = Regex.Match(parts[0], "^(.+?)[을를]? *부르는 말$");
        string[] calls = parts[1].Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        if (!match.Success || calls.Length == 0)
        {
            return false;
        }

        _calls[match.Groups[1].Value] = calls;
        return true;
    }

    private bool ReadLine(string section, string row, ref List<Line>? talk)
    {
        string[] parts = row.Split(new[] { ':', '：' }, 2, StringSplitOptions.TrimEntries);
        if (section.Length == 0 || parts.Length != 2 || parts[0].Length == 0 || parts[1].Length == 0)
        {
            return false;
        }

        if (talk is null)
        {
            talk = new List<Line>();
            _talks[section].Add(talk);
        }

        talk.Add(new Line(parts[0], parts[1]));
        return true;
    }
}
