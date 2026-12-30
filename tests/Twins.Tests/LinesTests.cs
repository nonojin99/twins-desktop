using Twins.Core;
using Xunit;

namespace Twins.Tests;

public class LinesTests
{
    private static readonly string[] Used =
    {
        "처음 인사", "이리 와", "술래잡기 시작", "잡았다", "못 잡았다", "달리기 시작", "달리기 끝",
        "수다", "나란히 앉기", "신난다", "높은 곳", "번쩍", "쿵", "콕",
        "집에 가자", "집에서 수다", "숨바꼭질 시작", "찾았다", "밖으로 나가기", "집이 흔들릴 때"
    };

    [Fact]
    public void BuiltInFile_IsCleanAndCoversEverySituationForBothChildren()
    {
        Lines lines = Lines.Parse(Lines.BuiltInText);
        Assert.Empty(lines.Problems);
        Assert.Equal("서아", lines.PigtailsName);
        Assert.Equal("서준", lines.BangsName);
        Assert.Equal(Used.Order(), lines.Sections.Order());
        foreach (string section in Used)
        {
            foreach (string first in new[] { "서아", "서준" })
            {
                for (int seed = 0; seed < 60; seed++)
                {
                    IReadOnlyList<Line> talk = lines.Pick(section, first, new Random(seed));
                    Assert.Equal(first, talk[0].Who);
                    Assert.All(talk, l => Assert.DoesNotContain("{", l.Text));
                    Assert.All(talk, l => Assert.Contains(l.Who, new[] { "서아", "서준" }));
                }
            }
        }
    }

    [Fact]
    public void EachChildUsesTheirOwnCallNames()
    {
        Lines lines = Lines.Parse("[둥이]\n양갈래 = 서아\n서아를 부르는 말 = 서아야\n서준을 부르는 말 = 쭈니, 쭈나\n[수다]\n가: {부름}!\n나: {부름}?");
        var bySeoa = new HashSet<string>();
        for (int seed = 0; seed < 50; seed++)
        {
            IReadOnlyList<Line> talk = lines.Pick("수다", "서아", new Random(seed));
            bySeoa.Add(talk[0].Text);
            Assert.Equal("서아야?", talk[1].Text);
        }

        Assert.Equal(new[] { "쭈나!", "쭈니!" }, bySeoa.Order());
    }

    [Fact]
    public void SwappingTheCharactersIsOneLine()
    {
        Lines lines = Lines.Parse(Lines.BuiltInText.Replace("양갈래 = 서아", "양갈래 = 서준"));
        Assert.Empty(lines.Problems);
        Assert.Equal("서준", lines.PigtailsName);
        Assert.Equal("서아", lines.BangsName);
    }

    [Theory]
    [InlineData("")]
    [InlineData("아무 말")]
    [InlineData("[둥이]\n양갈래 =\n[수다\n가 안녕")]
    [InlineData("[둥이]\n양갈래 = 하늘\n서아를 부르는 말 = 서아야\n서준을 부르는 말 = 쭈니")]
    [InlineData("[수다]\n모르는아이: 안녕")]
    [InlineData("[수다]\n: \n가:\n[모르는 상황]\n가: 응")]
    [InlineData("[]\n[둥이]\n를 부르는 말 = x\n = \n\0\0\0")]
    public void BrokenFile_StillTalksWithBuiltInLines(string text)
    {
        Lines lines = Lines.Parse(text);
        foreach (string section in Used)
        {
            Assert.NotEmpty(lines.Pick(section, lines.PigtailsName, new Random(1)));
            Assert.NotEmpty(lines.Pick(section, lines.BangsName, new Random(1)));
        }

        if (text.Length > 0)
        {
            Assert.NotEmpty(lines.Problems);
        }
    }

    [Fact]
    public void BadLineIsReportedWithItsNumber_AndTheRestIsKept()
    {
        Lines lines = Lines.Parse(Lines.BuiltInText.Replace("\r", "") + "\n[수다]\n점 두 개를 빼먹은 줄\n가: 새 대사야\n");
        string problem = Assert.Single(lines.Problems);
        Assert.Contains("점 두 개를 빼먹은 줄", problem);
        Assert.Contains(Enumerable.Range(0, 300), s => lines.Pick("수다", "서아", new Random(s))[0].Text == "새 대사야");
    }
}
