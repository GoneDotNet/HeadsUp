using GoneDotNet.HeadsUp.Services;

namespace GoneDotNet.HeadsUp.Tests;


public class AnswerMatcherTests
{
    static readonly string[][] Success = AnswerMatcher.ToPhrases(["correct", "close enough", "got it"]);
    static readonly string[][] Pass = AnswerMatcher.ToPhrases(["next question", "pass", "skip"]);

    static AnswerType? Detect(string heard, params string[] answer)
        => AnswerMatcher.Detect(AnswerMatcher.ToWords(heard), AnswerMatcher.ToPhrases(answer), Success, Pass);


    [Theory]
    [InlineData("star wars", "Star Wars")]
    [InlineData("is it beyonce", "Beyoncé")]
    [InlineData("oceans eleven", "Ocean's 11")]
    [InlineData("oceans 11", "Ocean's Eleven")]
    [InlineData("spiderman", "Spider-Man")]
    [InlineData("spider man", "Spiderman")]
    [InlineData("i think its star track", "Star Trek")]
    [InlineData("beatles", "The Beatles")]
    [InlineData("the lion king", "Lion King")]
    [InlineData("harry potter", "Harry Potter")]
    [InlineData("Harry Potter.", "Harry Potter")]
    [InlineData("tom and jerry", "Tom & Jerry")]
    [InlineData("leonardo dicaprio", "Leonardo DiCaprio")]
    [InlineData("leonardo de caprio", "Leonardo DiCaprio")]
    public void Matches_Spoken_Answer(string heard, string answer)
        => Assert.Equal(AnswerType.Success, Detect(heard, answer));


    [Theory]
    [InlineData("hat", "Cat")]
    [InlineData("compass", "Compass Rose")]
    [InlineData("it has a big nose", "Elephant")]
    [InlineData("star", "Star Wars")]
    public void Does_Not_Match_Something_Else(string heard, string answer)
        => Assert.Null(Detect(heard, answer));


    [Fact]
    public void Matches_Alternate_Versions()
        => Assert.Equal(AnswerType.Success, Detect("belle", "Bell", "Belle"));


    [Theory]
    [InlineData("pass")]
    [InlineData("ok skip this one")]
    [InlineData("next question")]
    public void Pass_Controls(string heard)
        => Assert.Equal(AnswerType.Pass, Detect(heard, "Elephant"));


    [Theory]
    [InlineData("compass")]
    [InlineData("next door neighbour")]
    public void Pass_Controls_Need_Whole_Words(string heard)
        => Assert.Null(Detect(heard, "Elephant"));


    [Fact]
    public void Answer_Wins_Over_Pass_Control()
        => Assert.Equal(AnswerType.Success, Detect("pass", "Pass"));


    [Theory]
    [InlineData("got it")]
    [InlineData("correct")]
    public void Success_Controls(string heard)
        => Assert.Equal(AnswerType.Success, Detect(heard, "Elephant"));


    [Fact]
    public void Ignores_Empty_Transcript()
        => Assert.Null(Detect("", "Elephant"));


    [Theory]
    [InlineData("kitten", "sitting", 3)]
    [InlineData("same", "same", 0)]
    public void Distance(string a, string b, int expected)
        => Assert.Equal(expected, AnswerMatcher.Distance(a, b, 10));


    [Fact]
    public void Distance_Gives_Up_Past_Max()
        => Assert.Equal(2, AnswerMatcher.Distance("abcdef", "uvwxyz", 1));
}
