using Microsoft.Extensions.Caching.Memory;
using Nexus.HttpClients.Authorization;

namespace Nexus.Iam.IntegrationTests.Products;

public sealed class SyntheticIndex
{
    private readonly MemoryCache cache;
    private string[] indexed = [];

    public SyntheticIndex(MemoryCache cache)
    {
        this.cache = cache;
    }

    public string[] DocumentIds { get { return [.. indexed]; } }

    public async Task<int> BuildAsync(HttpClient iam, string credential, string token, CancellationToken ct)
    {
        var status = await MachineAuthorization.AuthorizeAsync(iam, credential, token, "IAM",
            "Index.Start", "Index.Start", "r2", ct);
        // Only the fixed synthetic corpus is available to this service. No product data or grants are copied.
        if (status == 200) indexed = ["B", "A", "D"];
        return status;
    }

    public ProductFields Answer(Guid? tenant, Guid? actor, ProductCard[] cards)
    {
        // The synthetic index is already sorted by similarity. Apply top-k only inside the current scope.
        var visible = cards.ToDictionary(c => (string)c.Fields["name"]!);
        var candidates = indexed.Where(visible.ContainsKey).Take(2).ToArray();
        string Fragment(string id)
        {
            var cost = visible[id].Fields.GetValueOrDefault("costAmount") as decimal?;
            var key = (tenant, actor, "Retrieval", id, cost.HasValue);
            if (cache.TryGetValue(key, out (decimal? Cost, string Text) cached) && cached.Cost == cost)
                return cached.Text;

            var text = cost.HasValue ? $"说明 {id} 成本 {cost:0.##}" : $"说明 {id}";
            cache.Set(key, (cost, text), new MemoryCacheEntryOptions().SetSize(1)
                .SetAbsoluteExpiration(TimeSpan.FromMinutes(5)));
            return text;
        }

        var rerankInput = candidates.Select(id => (Id: id, Text: Fragment(id))).ToArray();
        var ranked = rerankInput.Reverse().ToArray();
        var modelInput = ranked.Select(item => item.Text).ToArray();
        return new ProductFields(new()
        {
            ["candidates"] = candidates,
            ["rerankInput"] = rerankInput.Select(item => item.Text).ToArray(),
            ["modelInput"] = modelInput,
            ["answer"] = string.Join("；", modelInput),
            ["citations"] = ranked.Select(item => item.Id).ToArray()
        });
    }
}
