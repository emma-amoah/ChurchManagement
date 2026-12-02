namespace ChurchManagement.Api.Services.Sms;

// A pack of prepaid text credit a church can buy. Prices are in pesewas (100 pesewas = GH₵1) to keep money in whole numbers.
public record SmsPack(string Id, int Credits, int PricePesewas)
{
    // The packs on sale. Bigger packs cost a little less per text. Change the numbers here to change the prices.
    public static readonly IReadOnlyList<SmsPack> All =
    [
        new("p500", 500, 2_500),
        new("p1000", 1_000, 5_000),
        new("p2000", 2_000, 9_500),
        new("p5000", 5_000, 22_500),
    ];

    public static SmsPack? Find(string? id) => All.FirstOrDefault(p => string.Equals(p.Id, id, StringComparison.OrdinalIgnoreCase));
}
