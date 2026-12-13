using System.Globalization;

namespace APP.Services.Rnd;

/// <summary>
/// Works out the plain arithmetic a procedure may contain: numbers, names, + - * / and brackets. Nothing else is
/// understood, so a procedure can never run code. Uses decimals, so 0.1 + 0.2 is exactly 0.3.
/// </summary>
internal sealed class RndArithmetic
{
    private const int MaxDepth = 50;
    private readonly string text;
    private readonly Func<string, decimal?> value;
    private int at;
    private int depth;

    private RndArithmetic(string text, Func<string, decimal?> value) => (this.text, this.value) = (text, value);

    /// <summary>The answer, or a sentence saying why there is none.</summary>
    internal static (decimal? Answer, string Problem) Evaluate(string expression, Func<string, decimal?> value)
    {
        var reader = new RndArithmetic(expression ?? "", value);
        try
        {
            var answer = reader.Sum();
            reader.Space();
            return reader.at < reader.text.Length ? (null, $"'{reader.text[reader.at]}' is not expected at position {reader.at + 1}") : (answer, null);
        }
        catch (FormatException problem) { return (null, problem.Message); }
        catch (DivideByZeroException) { return (null, "it divides by zero"); }
        catch (OverflowException) { return (null, "the answer is too large"); }
    }

    /// <summary>Checks the writing only. Every name must be one the stage records.</summary>
    internal static string Problem(string expression, IReadOnlySet<string> names)
    {
        string unknown = null;
        var (_, problem) = Evaluate(expression, name =>
        {
            if (!names.Contains(name)) unknown ??= name;
            return 1;
        });
        // With every name standing for 1, (a - b) is zero. That says nothing about the real values.
        return unknown is not null ? $"'{unknown}' is not recorded at this stage" : problem == "it divides by zero" ? null : problem;
    }

    private decimal Sum()
    {
        if (++depth > MaxDepth) throw new FormatException("it has too many brackets");
        var total = Product();
        while (Next() is '+' or '-') total = text[at++] == '+' ? total + Product() : total - Product();
        depth--;
        return total;
    }

    private decimal Product()
    {
        var total = Factor();
        while (Next() is '*' or '/') total = text[at++] == '*' ? total * Factor() : total / Factor();
        return total;
    }

    private decimal Factor()
    {
        var negative = false;
        while (Next() is '-' or '+') negative ^= text[at++] == '-';
        var answer = Single();
        return negative ? -answer : answer;
    }

    private decimal Single()
    {
        var next = Next();
        if (next == '(')
        {
            at++;
            var inner = Sum();
            if (Next() != ')') throw new FormatException("a bracket is not closed");
            at++;
            return inner;
        }
        var start = at;
        if (char.IsAsciiDigit(next) || next == '.')
        {
            while (at < text.Length && (char.IsAsciiDigit(text[at]) || text[at] == '.')) at++;
            return decimal.TryParse(text[start..at], NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var number)
                ? number : throw new FormatException($"'{text[start..at]}' is not a number");
        }
        if (!char.IsAsciiLetter(next)) throw new FormatException(next == '\0' ? "it is not finished" : $"'{next}' is not expected at position {at + 1}");
        while (at < text.Length && (char.IsAsciiLetterOrDigit(text[at]) || text[at] == '_')) at++;
        var name = text[start..at];
        return value(name) ?? throw new FormatException($"'{name}' has no value");
    }

    private void Space() { while (at < text.Length && char.IsWhiteSpace(text[at])) at++; }

    private char Next() { Space(); return at < text.Length ? text[at] : '\0'; }
}
