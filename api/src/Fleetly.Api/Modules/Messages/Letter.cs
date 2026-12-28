using System.Globalization;
using System.Net;
using System.Text;

namespace Fleetly.Api.Modules.Messages;

/// <summary>An e-mail before it is dressed: what it says, once, for its two forms (text and HTML).</summary>
internal sealed record Letter(
    string Locale, string SenderName, string? ReplyTo, string Recipient, string Subject, IReadOnlyList<string> Paragraphs,
    IReadOnlyList<(string Label, string Value)> Facts, (string Label, string Url)? Button, string Footer)
{
    public string Text()
    {
        var text = new StringBuilder();
        foreach (var paragraph in Paragraphs)
        {
            text.Append(paragraph).Append("\n\n");
        }

        foreach (var (label, value) in Facts)
        {
            text.Append(label).Append(Locale == "en" ? ": " : " : ").Append(value).Append('\n');
        }

        if (Button is { } button)
        {
            text.Append('\n').Append(button.Label).Append(Locale == "en" ? ": " : " : ").Append(button.Url).Append('\n');
        }

        return text.Append("\n-- \n").Append(SenderName).Append('\n').Append(Footer).Append('\n').ToString();
    }

    /// <summary>Tables and inline styles: what every mailbox displays. No picture is loaded from outside.</summary>
    public string Html()
    {
        var html = new StringBuilder();
        html.Append(Fixed, $"""
            <!doctype html>
            <html lang="{Locale}">
            <head><meta charset="utf-8"><meta name="viewport" content="width=device-width"><title>{E(Subject)}</title></head>
            <body style="margin:0;padding:24px 12px;background:#eef3f4;font-family:Arial,Helvetica,sans-serif;color:#12262b">
            <table role="presentation" width="100%" cellpadding="0" cellspacing="0"><tr><td align="center">
            <table role="presentation" width="100%" cellpadding="0" cellspacing="0" style="max-width:560px;background:#ffffff;border-radius:16px">
            <tr><td style="padding:24px 28px 8px;font-size:18px;font-weight:bold;color:#0b6e70">{E(SenderName)}</td></tr>
            <tr><td style="padding:8px 28px;font-size:16px;line-height:1.55">

            """);
        foreach (var paragraph in Paragraphs)
        {
            html.Append(Fixed, $"<p style=\"margin:0 0 14px\">{E(paragraph)}</p>\n");
        }

        html.Append("</td></tr>\n");
        if (Facts.Count > 0)
        {
            html.Append("<tr><td style=\"padding:4px 28px 12px\"><table role=\"presentation\" width=\"100%\" cellpadding=\"0\" cellspacing=\"0\" style=\"background:#f4f8f8;border-radius:12px;font-size:15px\">\n");
            foreach (var (label, value) in Facts)
            {
                html.Append(Fixed, $"<tr><td style=\"padding:9px 14px;color:#4b6268\">{E(label)}</td><td style=\"padding:9px 14px;font-weight:bold\" align=\"right\">{E(value)}</td></tr>\n");
            }

            html.Append("</table></td></tr>\n");
        }

        if (Button is { } button)
        {
            html.Append(Fixed, $"""
                <tr><td style="padding:8px 28px 20px"><a href="{E(button.Url)}" style="display:inline-block;background:#0b6e70;color:#ffffff;text-decoration:none;font-weight:bold;padding:13px 22px;border-radius:12px">{E(button.Label)}</a></td></tr>

                """);
        }

        return html.Append(Fixed, $"""
            <tr><td style="padding:14px 28px 24px;border-top:1px solid #e3ebec;font-size:13px;line-height:1.5;color:#4b6268">{E(Footer)}</td></tr>
            </table></td></tr></table>
            </body></html>
            """).ToString();
    }

    private static readonly CultureInfo Fixed = CultureInfo.InvariantCulture;

    private static string E(string text) => WebUtility.HtmlEncode(text);
}
