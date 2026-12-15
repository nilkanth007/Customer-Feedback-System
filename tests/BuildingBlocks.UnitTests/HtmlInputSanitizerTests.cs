using BuildingBlocks.Common.Sanitization;

namespace BuildingBlocks.UnitTests;

public class HtmlInputSanitizerTests
{
    private readonly HtmlInputSanitizer _sanitizer = new();

    [Fact]
    public void Null_input_returns_null() => Assert.Null(_sanitizer.Sanitize(null));

    [Fact]
    public void Formatting_tags_are_removed_but_text_is_kept() =>
        Assert.Equal("The staff was very rude", _sanitizer.Sanitize("The staff was <b>very</b> <i>rude</i>"));

    [Fact]
    public void Script_content_is_removed_entirely() =>
        Assert.Equal("Hello world", _sanitizer.Sanitize("Hello <script>alert('xss')</script>world"));

    [Fact]
    public void Event_handler_attributes_are_removed() =>
        Assert.Equal("click", _sanitizer.Sanitize("<a href=\"javascript:alert(1)\" onclick=\"steal()\">click</a>"));

    [Fact]
    public void Encoded_angle_brackets_are_stripped() =>
        Assert.Equal("a b", _sanitizer.Sanitize("a &lt; b"));

    [Fact]
    public void Whitespace_is_collapsed_and_trimmed() =>
        Assert.Equal("too many spaces", _sanitizer.Sanitize("   too    many \t spaces  "));

    [Fact]
    public void Control_characters_are_replaced() =>
        Assert.Equal("a b", _sanitizer.Sanitize("a\u0007b"));

    [Fact]
    public void Plain_text_with_punctuation_is_unchanged() =>
        Assert.Equal("Great service & fair prices!", _sanitizer.Sanitize("Great service & fair prices!"));
}
