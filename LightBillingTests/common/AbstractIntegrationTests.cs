using System;
using Db;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using NUnit.Framework;

namespace LightBillingTests.common;

[NonParallelizable]
public abstract class AbstractIntegrationTests
{
    protected ApplicationDbContext Db;
    private string previous;
    private string testConnection;

    [OneTimeSetUp]
    public void Init()
    {
        var source = Environment.GetEnvironmentVariable("LIGHTBILLING_TEST_DB");
        if (string.IsNullOrWhiteSpace(source))
            Assert.Ignore("Set LIGHTBILLING_TEST_DB for isolated PostgreSQL integration tests");

        previous = Environment.GetEnvironmentVariable("ConnectionStrings__db");
        var options = new NpgsqlConnectionStringBuilder(source)
        {
            Database = $"billing_test_{Guid.NewGuid():N}",
            Pooling = false
        };
        testConnection = options.ConnectionString;
        Environment.SetEnvironmentVariable("ConnectionStrings__db", testConnection);
        Db = new ApplicationDbContext();
        Db.Database.Migrate();
    }

    [OneTimeTearDown]
    public void DisposeDatabase()
    {
        Environment.SetEnvironmentVariable("ConnectionStrings__db", previous);
        if (Db == null) return;
        using (Db)
        {
            if (Db.Database.GetDbConnection().Database == new NpgsqlConnectionStringBuilder(testConnection).Database)
                Db.Database.EnsureDeleted();
        }
    }
}
