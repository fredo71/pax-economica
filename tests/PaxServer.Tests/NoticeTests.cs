// a formula that answers instead of failing says so in the notice log (NoticeLog), naming the value and the formula
public class NoticeTests
{
    [Theory]
    [InlineData("int", "2 ** -1", "\"2 ** -1\" at 2: 2 ** -1 has a negative exponent, so it gives 0")]
    [InlineData("float", "5 / 0", "\"5 / 0\" at 2: divides by zero, so it gives 1000000000000")]
    [InlineData("float", "0 / 0", "\"0 / 0\" at 2: divides by zero, so it gives 0")]
    [InlineData("int", "-5 // 0", "\"-5 // 0\" at 3: divides by zero, so it gives 0")]
    [InlineData("int", "7 % 0", "\"7 % 0\" at 2: divides by zero, so it gives 0")]
    [InlineData("int", "list[int]([5, 6])[9]", "\"list[int]([5, 6])[9]\" at 17: index 9 is past the end of a list of 2, so it reads item 1")]
    [InlineData("int", "list[int]()[0]", "\"list[int]()[0]\" at 11: indexes an empty list, so it gives the default")]
    [InlineData("ref(province)", "choice(list[ref(province)]())", "\"choice(list[ref(province)]())\" at 0: choice of an empty list, so it gives the default")]
    [InlineData("ref(province)", "max(list[ref(province)](), key=lambda p: p.institution_economy_province.gdp)", "\"max(list[ref(province)](), key=lambda p: p.institution_economy_province.gdp)\" at 0: max of an empty list, so it gives the default")]
    public void FormulaLogsItsNotice(string type, string formula, string expectedNotice)
    {
        GameState world = TestWorlds.LoadSmallWorld();
        NoticeLog.StartNew();
        FormulaProbe.RequireAnswer(world, type, formula);
        string notices = NoticeLog.ReadAll();
        Assert.Contains($"provinces.be_vwv.institution_economy_province.probe: {expectedNotice}", notices);
    }

    [Fact]
    public void FormulaWithNothingToSayLogsNothing()
    {
        GameState world = TestWorlds.LoadSmallWorld();
        NoticeLog.StartNew();
        FormulaProbe.RequireAnswer(world, "int", "list[int]([5, 6])[1]");
        string notices = NoticeLog.ReadAll();
        Assert.Equal("", notices);
    }
}
