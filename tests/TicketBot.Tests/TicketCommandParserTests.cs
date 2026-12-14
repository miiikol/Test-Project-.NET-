using TicketBot.Bot;
using Xunit;

namespace TicketBot.Tests;

public sealed class TicketCommandParserTests
{
    [Theory]
    [InlineData("/help")]
    [InlineData("help")]
    [InlineData("HELP")]
    [InlineData("帮助")]
    public void Parse_HelpCommands(string text) =>
        Assert.IsType<TicketCommand.Help>(TicketCommandParser.Parse(text));

    [Theory]
    [InlineData("/ticket 4", 4)]
    [InlineData("/TICKET 42", 42)]
    [InlineData("ticket 7", 7)]
    [InlineData("查询工单 4", 4)]
    [InlineData("查询工单 #15", 15)]
    [InlineData("工单 9", 9)]
    [InlineData("  工单#3  ", 3)]
    public void Parse_TicketLookup(string text, int expectedId)
    {
        var command = Assert.IsType<TicketCommand.Lookup>(TicketCommandParser.Parse(text));
        Assert.Equal(expectedId, command.TicketId);
    }

    [Theory]
    [InlineData("你好")]
    [InlineData("ticket abc")]
    [InlineData("工单 0")]
    [InlineData("/ticket -1")]
    [InlineData("查询工单")]
    public void Parse_UnknownFallsBackToEcho(string text) =>
        Assert.IsType<TicketCommand.Echo>(TicketCommandParser.Parse(text));

    [Fact]
    public void Parse_EmptyTextReturnsHelp()
    {
        Assert.IsType<TicketCommand.Help>(TicketCommandParser.Parse("   "));
        Assert.IsType<TicketCommand.Help>(TicketCommandParser.Parse(null));
    }
}
