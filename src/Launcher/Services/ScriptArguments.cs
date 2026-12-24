/*
 * Mosaic UI for WPF
 *
 * @project lead      : Blake Pell
 * @website           : https://www.blakepell.com
 * @website           : https://www.apexgate.net
 * @copyright         : Copyright (c), 2023-2026 All rights reserved.
 * @license           : MIT - https://opensource.org/license/mit/
 */

using System.Text;
using System.Text.RegularExpressions;

namespace Launcher.Services;

/// <summary>
/// Passes what the user typed after a script's name to the script.
/// </summary>
/// <remarks>
/// Arguments are separated by spaces, and text in double quotes is one argument. In the script, <c>%1</c> to <c>%9</c>
/// stand for the arguments, <c>%0</c> for everything that was typed, and <c>%%</c> for a percent sign. BbsNavigator's
/// aliases use the same placeholders.
/// </remarks>
internal static partial class ScriptArguments
{
    /// <summary>
    /// Returns a script with its placeholders replaced. An argument that was not typed is empty.
    /// </summary>
    /// <param name="script">The source code.</param>
    /// <param name="arguments">Everything that was typed after the script's name.</param>
    public static string Apply(string script, string arguments)
    {
        var values = Split(arguments);
        return Placeholder().Replace(script, match =>
        {
            var token = match.Value[1];
            var index = token - '0';
            return token == '%' ? "%"
                : index == 0 ? Escape(arguments.Trim())
                : index <= values.Count ? Escape(values[index - 1])
                : "";
        });
    }

    /// <summary>
    /// Returns whether a script has a placeholder for an argument.
    /// </summary>
    public static bool IsUsedBy(string script) => Placeholder().Matches(script).Any(x => x.Value != "%%");

    /// <summary>
    /// Splits text into arguments. A quote that is not closed runs to the end of the text.
    /// </summary>
    internal static IReadOnlyList<string> Split(string text)
    {
        var arguments = new List<string>();
        var current = new StringBuilder();
        bool isQuoted = false, hasArgument = false;

        foreach (var c in text)
        {
            if (c == '"')
            {
                // Two quotes with nothing between them are an empty argument.
                isQuoted = !isQuoted;
                hasArgument = true;
            }
            else if (isQuoted || !char.IsWhiteSpace(c))
            {
                current.Append(c);
                hasArgument = true;
            }
            else if (hasArgument)
            {
                arguments.Add(current.ToString());
                current.Clear();
                hasArgument = false;
            }
        }

        if (hasArgument)
        {
            arguments.Add(current.ToString());
        }

        return arguments;
    }

    /// <summary>
    /// Escapes the characters that would end or change a string in the script.
    /// </summary>
    private static string Escape(string value)
    {
        return value.Replace(@"\", @"\\").Replace("\"", "\\\"").Replace("'", @"\'").Replace("`", @"\`").Replace("$", @"\$")
            .Replace("\r", @"\r").Replace("\n", @"\n");
    }

    // An encoded character in a web address, such as %20 or %2F, is not a placeholder.
    [GeneratedRegex("%(?:%|[0-9](?![0-9A-F]))")]
    private static partial Regex Placeholder();
}
