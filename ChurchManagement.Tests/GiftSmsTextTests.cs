using ChurchManagement.Api.Helpers;
using Xunit;

namespace ChurchManagement.Tests;

public class GiftSmsTextTests
{
    [Fact]
    public void Confirmed_names_the_member_type_amount_and_church()
    {
        var text = GiftSmsText.Confirmed("Ama", "Tithe", 200m, "Grace Chapel");
        Assert.Equal("Hello Ama, we have received your Tithe gift of GHS 200.00. God bless you. - Grace Chapel", text);
    }

    [Fact]
    public void Rejected_includes_the_transaction_id_and_what_to_do()
    {
        var text = GiftSmsText.Rejected("Kofi", 50.5m, "12345678901", "Grace Chapel");
        Assert.Contains("GHS 50.50", text);
        Assert.Contains("ID 12345678901", text);
        Assert.Contains("see the treasurer", text);
        Assert.EndsWith("- Grace Chapel", text);
    }

    [Fact]
    public void A_missing_first_name_falls_back_to_friend()
    {
        Assert.StartsWith("Hello friend,", GiftSmsText.Confirmed("  ", "Offering", 10m, "Grace Chapel"));
    }

    [Fact]
    public void A_long_church_name_is_cut_so_the_text_stays_short()
    {
        var text = GiftSmsText.Confirmed("Ama", "Tithe", 200m, new string('A', 90));
        Assert.True(text.Length <= 160, $"{text.Length} characters");
    }

    [Fact]
    public void Amount_uses_a_dot_whatever_the_culture()
    {
        var old = System.Threading.Thread.CurrentThread.CurrentCulture;
        try
        {
            System.Threading.Thread.CurrentThread.CurrentCulture = new System.Globalization.CultureInfo("fr-FR");
            Assert.Contains("GHS 1234.50", GiftSmsText.Confirmed("Ama", "Tithe", 1234.5m, "Grace Chapel"));
        }
        finally { System.Threading.Thread.CurrentThread.CurrentCulture = old; }
    }
}
