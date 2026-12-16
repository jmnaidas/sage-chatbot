using System.Globalization;
using System.Text.RegularExpressions;

namespace Sage.Api;

// Only complete, unambiguous scalar requests. No expression execution or implicit unit conversion.
public static class ScalarAnswer
{
    private const string Number = @"(\d{1,9}(?:\.\d{1,5})?)";
    private const string Start = @"^\s*(?:(?:please\s+)?(?:compute|calculate|find|what is|solve|magkano ang|ilan ang)\s+)?";
    private const string End = @"[.?\s]*(?:(?:return |give |output )?(?:just the number|only the number|number only|digits only|sagot lang)[.!\s]*)?$";
    public static string? TryAnswer(string prompt)
    {
        var culture = CultureInfo.InvariantCulture;
        string Format(decimal value) => value.ToString("0.############", culture);
        Match Parse(string pattern) => Regex.Match(prompt, Start + pattern, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(100));
        var math = Parse(Number + @"\s*(% of|percent of|% ng|[+*/×÷-])\s*" + Number + End);
        if (math.Success)
        {
            var a = decimal.Parse(math.Groups[1].Value, culture);
            var b = decimal.Parse(math.Groups[3].Value, culture);
            return math.Groups[2].Value switch {
                "+" => Format(a+b), "-" => Format(a-b), "*" or "×" => Format(a*b),
                "/" or "÷" => b == 0 ? null : Format(a/b), _ => Format(a*b/100)
            };
        }
        var circuit = Parse(@"(?:the )?(current and power|current|power) (?:for|with|through) " + Number +
            @"\s*(?:V|volts?) across (?:a )?" + Number + @"\s*(?:Ω|ohms?)(?: resistor)?[.?\s]*(?:exactly two lines with units[.!\s]*)?$");
        if (!circuit.Success) return null;
        var volts = decimal.Parse(circuit.Groups[2].Value, culture);
        var ohms = decimal.Parse(circuit.Groups[3].Value, culture);
        if (ohms == 0) return null;
        var current = $"I = {Format(volts/ohms)} A";
        var power = $"P = {Format(volts*volts/ohms)} W";
        return circuit.Groups[1].Value.ToLowerInvariant() switch {
            "current" => current, "power" => power, _ => current + "\n" + power
        };
    }
}
