using Nexus.Observability.PostgreSql;
using Npgsql;
using Xunit;

namespace Nexus.Observability.Tests.PostgreSql;

public sealed class PostgreSqlQueryTests
{
    public PostgreSqlQueryTests()
    {
    }

    [Fact]
    public void Parameter_values_and_names_do_not_identify_a_query()
    {
        using var first = new NpgsqlCommand("SELECT i.\"Name\" FROM items AS i WHERE i.id = @first");
        first.Parameters.AddWithValue("first", "secret-first");
        using var second = new NpgsqlCommand("select i.\"Name\" FROM items AS i\nWHERE i.id=$1");
        second.Parameters.AddWithValue("secret-second");
        var query = new PostgreSqlQuery(first.CommandText);
        var other = new PostgreSqlQuery(second.CommandText);
        Assert.Equal("SELECT # . # FROM # AS # WHERE # . # = ?", query.Template);
        Assert.Equal(query.Template, other.Template);
        Assert.Matches("^[0-9a-f]{64}$", query.Fingerprint);
        Assert.Equal(query.Fingerprint, other.Fingerprint);
        Assert.NotEqual(query.Fingerprint, new PostgreSqlQuery("SELECT $1").Fingerprint);
    }

    [Theory]
    [InlineData("SELECT 'secret-literal'")]
    [InlineData("SELECT $$secret-dollar$$")]
    [InlineData("SELECT $secret$body$secret$")]
    [InlineData("SELECT $1 /* secret-comment */")]
    [InlineData("SELECT @parameter -- secret-comment")]
    [InlineData("SELECT @parameter; DELETE FROM users")]
    [InlineData("SELECT 1234567")]
    public void Unsafe_sql_has_no_template_or_fingerprint(string text)
    {
        var query = new PostgreSqlQuery(text);
        Assert.Equal("SELECT", query.Operation);
        Assert.Null(query.Template);
        Assert.Null(query.Fingerprint);
    }
}
