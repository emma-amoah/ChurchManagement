using System.Net;
using System.Text.RegularExpressions;

namespace ChurchManagement.Api.Services.Email;

// Turns the plain-text body the app already produces into a simple, safe HTML email.
// Everything is HTML-encoded first; only web addresses are turned into links.
public static partial class EmailTemplate
{
    [GeneratedRegex(@"https?://[^\s<]+", RegexOptions.IgnoreCase)]
    private static partial Regex UrlPattern();

    public static string ToHtml(string productName, string body)
    {
        var encoded = WebUtility.HtmlEncode(body.Replace("\r\n", "\n"));
        var linked = UrlPattern().Replace(encoded, m =>
            $"<a href=\"{m.Value}\" style=\"color:#2f5190\">{m.Value}</a>");
        var paragraphs = string.Join("",
            linked.Split("\n\n", StringSplitOptions.RemoveEmptyEntries)
                  .Select(p => $"<p style=\"margin:0 0 14px\">{p.Replace("\n", "<br>")}</p>"));

        return $"""
            <!doctype html>
            <html><body style="margin:0;background:#f4f6f9;font-family:Arial,Helvetica,sans-serif;color:#1b2333">
              <div style="max-width:560px;margin:0 auto;padding:24px 16px">
                <div style="background:#051227;color:#ffffff;padding:16px 24px;border-radius:10px 10px 0 0;font-size:18px;font-weight:bold;letter-spacing:1px">{WebUtility.HtmlEncode(productName)}</div>
                <div style="background:#ffffff;padding:24px;border-radius:0 0 10px 10px;line-height:1.55;font-size:15px">{paragraphs}</div>
                <p style="text-align:center;color:#7a8499;font-size:12px;margin:14px 0 0">Sent by {WebUtility.HtmlEncode(productName)}</p>
              </div>
            </body></html>
            """;
    }
}
