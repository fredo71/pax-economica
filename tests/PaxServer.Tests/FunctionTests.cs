// the functions of Fixtures/Functions/working.json called from a formula on the small world, and every problem
// Fixtures/Functions/refused.json must be refused with. every answer was worked out by hand before it was written here
public class FunctionTests
{
    [Theory]
    [InlineData("float", "double(2.5)", "5")]
    [InlineData("int", "count_to(5)", "10")]
    [InlineData("int", "count_to(0)", "0")]
    [InlineData("ref(province)", "first_rich(provinces.be_vwv.institution_geography.neighbors, 60)", "fr_62")]
    [InlineData("ref(province)", "first_rich(provinces.be_vwv.institution_geography.neighbors, 99999)", "nowhere")]
    [InlineData("list[int]", "squares(4)", "[100, 4, 9, 16]")]
    [InlineData("list[int]", "squares(0)", "[100]")]
    [InlineData("int", "forever(1)", "0")]
    [InlineData("int", "route_length(provinces.nl_nb, provinces.fr_62)", "2")]
    [InlineData("int", "route_length(provinces.fr_62, provinces.fr_62)", "0")]
    [InlineData("int", "route_length(provinces.nl_nb, provinces.nowhere)", "-1")]
    [InlineData("list[int]", "set_at(0)", "[9, 2, 3]")]
    [InlineData("list[int]", "set_at(-1)", "[1, 2, 9]")]
    [InlineData("list[int]", "set_at(-3)", "[9, 2, 3]")]
    [InlineData("list[int]", "set_at(-4)", "[1, 2, 3]")]
    [InlineData("list[int]", "set_at(3)", "[1, 2, 3, 9]")]
    [InlineData("list[int]", "set_at(5)", "[1, 2, 3, 0, 0, 9]")]
    [InlineData("int", "len(set_at(1003))", "1004")]
    [InlineData("int", "set_at(1003)[1003]", "9")]
    [InlineData("list[int]", "set_at(1004)", "[1, 2, 3]")]
    [InlineData("list[float]", "set_on_empty(2)", "[0, 0, 0.5]")]
    [InlineData("list[float]", "set_on_empty(-1)", "[]")]
    [InlineData("int", "grow_forever()", "0")]
    [InlineData("list[int]", "copy_then_grow()", "[1, 2]")]
    [InlineData("list[float]", "widen()", "[1, 2]")]
    [InlineData("bool", "roll() == roll()", "False")]
    [InlineData("bool", "roll_twice()[0] == roll_twice()[1]", "False")]
    [InlineData("int", "grow_copy(list[int]([1, 2]))", "3")]
    [InlineData("list[list[int]]", "write_back(list[list[int]]([list[int]([1]), list[int]()]))", "[[1, 1], [1]]")]
    [InlineData("list[int]", "return_copy(list[int]([3]))", "[3]")]
    [InlineData("int", "read_parameter(list[int]([1, 2, 3]))", "6")]
    public void FunctionGivesItsAnswer(string type, string formula, string expected)
    {
        GameState world = TestWorlds.LoadSmallWorldWith("working");
        string answer = FormulaProbe.RequireAnswer(world, type, formula);
        Assert.Equal(expected, answer);
    }

    [Theory]
    [InlineData("functions.no_return: its last statement must be a return, so no path can end without an answer")]
    [InlineData("functions.wrong_result line 2: \"return x / 2\": the result must be an int, found a float")]
    [InlineData("functions.changes_type line 3: \"y = 0.5\": y must be an int, found a float")]
    [InlineData("functions.reads_too_soon line 4: \"return y\" at 7: y is not a parameter or a local here: a local assigned inside a block (a loop, an if) lives only in that block, so assign it before the block to use it after")]
    [InlineData("functions.loops_while line 2: \"while x > 0:\": while is not allowed: loop over a list, or over range(n), which always ends")]
    [InlineData("functions.stray_break line 2: \"break\": break and continue are only written inside a for loop")]
    [InlineData("functions.bad_condition line 2: \"if x:\": a condition must be a bool, found an int")]
    [InlineData("functions.bad_append line 3: \"xs.append(0.5)\": an item of xs must be an int, found a float")]
    [InlineData("functions.not_a_list line 2: \"x.append(1)\": x is not a local list, so it cannot be changed")]
    [InlineData("functions.misnamed line 1: \"def other_name(x: int) -> int:\": the def names other_name, but the function is filed as misnamed")]
    [InlineData("functions.untyped line 1: \"def untyped(x) -> int:\": each parameter is written name: type")]
    [InlineData("functions.loose_line line 2: \"x + 1\": only name.append(item) can stand alone on a line; anything else is an assignment, a loop, an if or a return")]
    [InlineData("functions.bad_indent line 3: \"z = 2\": is indented more than the line before it")]
    [InlineData("functions.uses_sibling line 2: \"return growth\" at 7: growth is not a parameter or a local: a function sits on no holder, so it reads the game through its parameters or from the roots (provinces, actors, entities, world)")]
    [InlineData("functions.sum: the name already means something")]
    [InlineData("functions.half_written line 2: \"return x +\" at 10: expected a value, found the end of the formula")]
    [InlineData("functions.unclosed_text line 2: \"return \"abc\" at 7: this text has no closing quote")]
    [InlineData("functions.alias line 3: \"ys = xs\": ys would be a second name for a list that already exists, which Python shares and this language copies: to copy it openly, write ys = list[T](that list), T being the type of its items")]
    [InlineData("functions.alias_declared line 3: \"ys: list[int] = xs\": ys would be a second name for a list that already exists, which Python shares and this language copies: to copy it openly, write ys = list[T](that list), T being the type of its items")]
    [InlineData("functions.alias_game line 2: \"ns = provinces.be_vwv.institution_geography.neighbors\": ns would be a second name for a list that already exists, which Python shares and this language copies: to copy it openly, write ns = list[T](that list), T being the type of its items")]
    [InlineData("functions.narrow line 3: \"return list[int](xs)\" at 17: an item of the copied list must be an int, found a float")]
    [InlineData("functions.copies_a_number line 2: \"return list[int](5)\" at 17: list[T](...) takes nothing, one list written [a, b], a comprehension, or a list to copy, found an int")]
    [InlineData("functions.grow_parameter line 2: \"xs.append(1)\": xs holds a list Python would share with the caller or the loop's list, and change there too: copy it into a new local first, with list[T](xs), and change the copy")]
    [InlineData("functions.set_parameter line 2: \"xs[0] = 1\": xs holds a list Python would share with the caller or the loop's list, and change there too: copy it into a new local first, with list[T](xs), and change the copy")]
    [InlineData("functions.grow_row line 4: \"row.append(1)\": row holds a list Python would share with the caller or the loop's list, and change there too: copy it into a new local first, with list[T](row), and change the copy")]
    [InlineData("functions.keep_row line 4: \"kept.append(row)\": a list put into kept would also stay under its own name, which Python shares and this language copies: to copy it openly, write list[T](that list), T being the type of its items")]
    [InlineData("functions.keep_row line 5: \"kept[0] = row\": a list put into kept would also stay under its own name, which Python shares and this language copies: to copy it openly, write list[T](that list), T being the type of its items")]
    [InlineData("functions.return_parameter line 2: \"return xs\": this list is shared with the caller or the loop's list in Python, so the caller would receive the original: return a copy, with list[T](...) around it")]
    [InlineData("functions.return_row line 3: \"return row\": this list is shared with the caller or the loop's list in Python, so the caller would receive the original: return a copy, with list[T](...) around it")]
    [InlineData("functions.calls_itself: calls itself, directly or through other functions: recursion is not allowed")]
    [InlineData("functions.ping: calls itself, directly or through other functions: recursion is not allowed")]
    [InlineData("functions.pong: calls itself, directly or through other functions: recursion is not allowed")]
    public void FunctionIsRefused(string expectedProblem)
    {
        string problems = TestWorlds.FindFunctionProblems("refused");
        Assert.Contains(expectedProblem, problems);
    }

    [Fact]
    public void FunctionOverItsBudgetGivesTheDefaultAndLogs()
    {
        GameState world = TestWorlds.LoadSmallWorldWith("working");
        NoticeLog.StartNew();
        string answer = FormulaProbe.RequireAnswer(world, "int", "forever(1)");
        string notices = NoticeLog.ReadAll();
        Assert.Equal("0", answer);
        Assert.Contains($"functions.forever: went over its budget of {FunctionRunner.StepBudget} steps, so it gives the default of its result type", notices);
    }

    [Fact]
    public void AssigningPastTheEndLogs()
    {
        GameState world = TestWorlds.LoadSmallWorldWith("working");
        NoticeLog.StartNew();
        FormulaProbe.RequireAnswer(world, "list[int]", "set_at(5)");
        string notices = NoticeLog.ReadAll();
        Assert.Contains("functions.set_at line 3: \"xs[i] = 9\": xs[5] is out of range for a list of 3, so 2 defaults are added before the item", notices);
    }
}
