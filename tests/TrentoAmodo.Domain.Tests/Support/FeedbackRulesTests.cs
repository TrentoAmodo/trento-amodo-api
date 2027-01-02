using TrentoAmodo.Domain.Support;

namespace TrentoAmodo.Domain.Tests.Support;

public class FeedbackRulesTests
{
    [Theory]
    [InlineData("The map does not load", true)]
    [InlineData("", false)]
    [InlineData("  \n ", false)]
    [InlineData("a\0b", false)]
    public void Description_must_have_readable_text(string description, bool valid) =>
        Assert.Equal(valid, FeedbackRules.IsValidDescription(description));

    [Fact]
    public void Description_length_is_limited()
    {
        var max = new string('a', FeedbackRules.MaxDescriptionLength);

        Assert.True(FeedbackRules.IsValidDescription($"  {max}  "));
        Assert.False(FeedbackRules.IsValidDescription(max + "a"));
    }

    [Fact]
    public void An_emoji_counts_as_one_character() =>
        Assert.True(FeedbackRules.IsValidDescription(
            string.Concat(Enumerable.Repeat("👍🏽", FeedbackRules.MaxDescriptionLength))));
}
