using Xunit;

namespace Nexus.Architecture.Tests.Rules;

public sealed class ProtectedQueryRuleTests
{
    public ProtectedQueryRuleTests()
    {
    }

    [Theory]
    [InlineData("db.Products.FromSqlRaw(sql)")]
    [InlineData("db.Database.ExecuteSqlInterpolatedAsync(command)")]
    [InlineData("db.Database.SqlQuery<int>(command)")]
    [InlineData("command.CommandType = System.Data.CommandType.StoredProcedure")]
    [InlineData("new global::Npgsql.NpgsqlConnection(connection)")]
    [InlineData("db.Database.GetDbConnection().CreateCommand()")]
    [InlineData("rows.IgnoreQueryFilters()")]
    [InlineData("rows.ExecuteDeleteAsync()")]
    [InlineData("rows.ExecuteUpdate(changes)")]
    public void Uncontrolled_commands_are_rejected_in_business_code_and_the_sample_adapter(string expression)
    {
        var body = $"internal class Read {{ object Run() => {expression}; }}";
        Assert.NotNull(SourceRules.Check("Nexus.Goods.Application", "Orders/Read.cs",
            $"namespace Nexus.Goods.Orders; {body}"));
        Assert.NotNull(CheckProduct(body));
    }

    [Theory]
    [InlineData("using Data = global::Nexus.Iam.EntityFrameworkCore;")]
    [InlineData("using Nexus.File.Files;")]
    [InlineData("internal class Read { Nexus.Iam.Users.IUserDirectoryRepository users; }")]
    [InlineData("internal class Read { IamDbContext iam; }")]
    [InlineData("internal class Read { object Run() => db.Products.Local; }")]
    [InlineData("internal class Read { object Run() => db.Set<Product>().FindAsync(id); }")]
    [InlineData("internal class Read { object Run(DbSet<Product> products) => products.FindAsync(id); }")]
    public void The_colocated_sample_cannot_read_other_modules_or_take_unfiltered_local_objects(string body)
    {
        Assert.NotNull(CheckProduct(body));
    }

    [Theory]
    [InlineData("internal class Read { object Run() => db.Set<OrderingCustomer>().AnyAsync(c => c.Code == code); }")]
    [InlineData("internal class Read { object Run() => db.Set<ProductOrder>().Select(o => o.CustomerId); }")]
    [InlineData("internal class Read { object Run() => rows.Filter(db.Set<OrderingCustomer>().Where(predicate)); }")]
    [InlineData("internal class Read { object Run(DbSet<OrderingCustomer> customers) => customers.ToListAsync(); }")]
    [InlineData("using Alias = OrderingCustomer; internal class Read { object Run() => db.Set<Alias>(); }")]
    public void Integrity_checks_cannot_open_a_customer_or_order_query(string body)
    {
        Assert.NotNull(CheckProduct(body));
    }

    [Fact]
    public void Scoped_search_and_public_contracts_are_allowed()
    {
        Assert.Null(CheckProduct("""
            using Nexus.Iam.Pagination;
            internal class Read
            {
                // IgnoreQueryFilters and SQL are not executable here.
                object Run() => products.Query().Where(p => EF.Functions.Like(p.Name, pattern)).CountAsync();
            }
            """));
    }

    private static string? CheckProduct(string body) => SourceRules.Check("Nexus.Iam.IntegrationTests",
        "Products/ProductRepository.cs", "namespace Nexus.Iam.IntegrationTests.Products; " + body);
}
