using Backend.Controllers.DTOs;
using Backend.Database;
using Backend.QueryExtensions;
using Microsoft.EntityFrameworkCore;

namespace Backend.Tests.QueryExtensions;

/// <summary>
/// The other query extension tests run against in-memory collections, which accept any C# expression.
/// These tests make sure the search filters and relevance ordering can also be translated to PostgreSQL SQL.
/// Generating the SQL does not open a database connection.
/// </summary>
public class SearchSqlTranslationTests
{
    private static PostgresDbContext CreateContext()
    {
        var options = new DbContextOptionsBuilder<PostgresDbContext>()
            .UseNpgsql("Host=localhost;Database=translation-only")
            .Options;
        return new PostgresDbContext(options);
    }

    [Fact]
    public void MemberSearch_TranslatesToSql()
    {
        using var db = CreateContext();
        var dto = new GetMembersDto { Search = "jansen +31 6 12", Page = 2, PageSize = 10 };

        var sql = db.Members.Filter(dto).OrderBySearchRelevance(dto).ApplyPaging(dto).ToQueryString();

        Assert.Contains("ORDER BY CASE", sql);
    }

    [Fact]
    public void MemberPhoneSearch_TranslatesToSql()
    {
        using var db = CreateContext();
        var dto = new GetMembersDto { Search = "06 1234 5678" };

        var sql = db.Members.Filter(dto).OrderBySearchRelevance(dto).ToQueryString();

        Assert.Contains("0612345678", sql);
    }

    [Fact]
    public void ActivitySearch_WithPaging_TranslatesToSql()
    {
        using var db = CreateContext();
        var dto = new GetActivitiesDTO { IncludePast = true, Search = "nova borrel", Page = 1, PageSize = 20 };

        var sql = db.Activities
            .Filter(dto, isBoard: true, userGroupIds: [], isLoggedIn: true)
            .ApplyPaging(dto)
            .ToQueryString();

        Assert.Contains("ORDER BY CASE", sql);
        Assert.Contains("Groups", sql);
    }
}
