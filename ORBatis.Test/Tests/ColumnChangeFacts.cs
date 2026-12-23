using System;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.Linq;
using System.Threading.Tasks;
using IBatisNet.Common.Utilities;
using IBatisNet.DataMapper;
using IBatisNet.DataMapper.Configuration;
using ORBatis.Test.Common;
using Xunit;

namespace ORBatis.Test.Tests;

public class ColumnChangeRow
{
    public int Id { get; set; }
    public int First { get; set; }
    public int Second { get; set; }
    public DateTime Date { get; set; }
    public string Name { get; set; }
}

// The statement's text is its parameter, so one statement returns the column sets a table has before and after a script.
[Collection("Database")]
public class ColumnChangeFacts
{
    const string Original = "select 1 as Id, 10 as First, 20 as Second, cast('2026-01-15' as datetime) as Date, 'hello' as Name";
    const string Dropped = "select 1 as Id, 20 as Second, cast('2026-01-15' as datetime) as Date, 'hello' as Name";
    const string Added = "select 1 as Id, 99 as Unmapped, 10 as First, 20 as Second, cast('2026-01-15' as datetime) as Date, 'hello' as Name";
    const string Moved = "select 1 as Id, 20 as Second, 10 as First, 'hello' as Name, cast('2026-01-15' as datetime) as Date";

    const string SwappedWithinAType = "select 1 as Id, 20 as Second, 10 as First, cast('2026-01-15' as datetime) as Date, 'hello' as Name";

    public static TheoryData<string, string, int> Changes => new TheoryData<string, string, int>
    {
        { Original, Dropped, 0 },
        { Original, Added, 10 },
        { Original, Moved, 10 },
        { Original, SwappedWithinAType, 10 },
        { Dropped, Original, 10 },
    };

    private static ISqlMapper BuildMapper()
    {
        var sqlMapConfig = Resources.GetEmbeddedResourceAsXmlDocument("ORBatis.Test.Config.SqlMapColumnChange.config, ORBatis.Test");
        var builder = new DomSqlMapBuilder()
        {
            Properties = new NameValueCollection()
            {
                { "ConnectionString", Constants.ConnectionString }
            }
        };
        return builder.Configure(sqlMapConfig);
    }

    private static void AssertRow(ColumnChangeRow row, int first)
    {
        Assert.Equal(1, row.Id);
        Assert.Equal(first, row.First);
        Assert.Equal(20, row.Second);
        Assert.Equal(new DateTime(2026, 1, 15), row.Date);
        Assert.Equal("hello", row.Name);
    }

    [Theory]
    [MemberData(nameof(Changes))]
    public void Query_ReadsEachColumnIntoItsProperty_AfterTheColumnsChange(string before, string after, int first)
    {
        var mapper = BuildMapper();

        using (var session = mapper.CreateSqlMapSession())
        {
            session.OpenConnection();

            mapper.QueryForList<ColumnChangeRow>("ColumnChange.Select", before, session);

            AssertRow(Assert.Single(mapper.QueryForList<ColumnChangeRow>("ColumnChange.Select", after, session)), first);
        }
    }

    [Theory]
    [MemberData(nameof(Changes))]
    public async Task QueryAsync_ReadsEachColumnIntoItsProperty_AfterTheColumnsChange(string before, string after, int first)
    {
        var mapper = BuildMapper();

        await using (var session = mapper.CreateSqlMapSession())
        {
            await session.OpenConnectionAsync();

            await mapper.QueryForListAsync<ColumnChangeRow>("ColumnChange.Select", before, session);

            AssertRow(Assert.Single(await mapper.QueryForListAsync<ColumnChangeRow>("ColumnChange.Select", after, session)), first);
        }
    }

    [Fact]
    public void ExplicitResultMap_ReadsByName_AfterAColumnIsDropped()
    {
        var mapper = BuildMapper();

        using (var session = mapper.CreateSqlMapSession())
        {
            session.OpenConnection();

            mapper.QueryForList<ColumnChangeRow>("ColumnChange.SelectExplicit", Original, session);

            AssertRow(Assert.Single(mapper.QueryForList<ColumnChangeRow>("ColumnChange.SelectExplicit", Dropped, session)), 0);
        }
    }

    [Fact]
    public async Task EachResultSet_IsReadByItsOwnColumns()
    {
        var mapper = BuildMapper();

        await using (var session = mapper.CreateSqlMapSession())
        {
            await session.OpenConnectionAsync();

            var rows = new List<ColumnChangeRow>();
            mapper.QueryForList<ColumnChangeRow>("ColumnChange.Select", $"{Original}; {Dropped}", rows, session);
            Assert.Collection(rows, x => AssertRow(x, 10), x => AssertRow(x, 0));

            rows.Clear();
            await mapper.QueryForListAsync("ColumnChange.Select", $"{Original}; {Dropped}", rows, session);
            Assert.Collection(rows, x => AssertRow(x, 10), x => AssertRow(x, 0));

            var delegated = await mapper.QueryWithRowDelegateAsync<ColumnChangeRow>("ColumnChange.Select", $"{Original}; {Dropped}",
                (row, _, list) => list.Add((ColumnChangeRow)row), session);
            Assert.Collection(delegated, x => AssertRow(x, 10), x => AssertRow(x, 0));
        }
    }

    [Fact]
    public async Task ExplicitResultMap_ReadsEachResultSetByItsOwnColumns()
    {
        var mapper = BuildMapper();

        await using (var session = mapper.CreateSqlMapSession())
        {
            await session.OpenConnectionAsync();

            var rows = mapper.QueryForList<ColumnChangeRow>("ColumnChange.SelectExplicit", $"{Original}; {Dropped}", session);
            Assert.Collection(rows, x => AssertRow(x, 0), x => AssertRow(x, 0));

            rows = await mapper.QueryForListAsync<ColumnChangeRow>("ColumnChange.SelectExplicit", $"{Original}; {Dropped}", session);
            Assert.Collection(rows, x => AssertRow(x, 0), x => AssertRow(x, 0));

            rows = await mapper.QueryWithRowDelegateAsync<ColumnChangeRow>("ColumnChange.SelectExplicit", $"{Original}; {Dropped}",
                (row, _, list) => list.Add((ColumnChangeRow)row), session);
            Assert.Collection(rows, x => AssertRow(x, 0), x => AssertRow(x, 0));
        }
    }

    [Fact]
    public void ExplicitResultMap_IgnoresCase_AndReadsTheFirstOfTwoColumnsWithOneName()
    {
        var mapper = BuildMapper();

        using (var session = mapper.CreateSqlMapSession())
        {
            session.OpenConnection();

            const string sql = "select 1 as ID, 20 as second, 21 as Second, cast('2026-01-15' as datetime) as Date, 'hello' as Name";
            AssertRow(Assert.Single(mapper.QueryForList<ColumnChangeRow>("ColumnChange.SelectExplicit", sql, session)), 0);
        }
    }

    [Fact]
    public void ExplicitResultMap_Throws_WhenAMappedColumnIsMissing()
    {
        var mapper = BuildMapper();

        using (var session = mapper.CreateSqlMapSession())
        {
            session.OpenConnection();

            Assert.Throws<IndexOutOfRangeException>(() => mapper.QueryForList<ColumnChangeRow>("ColumnChange.SelectExplicit", "select 1 as Id", session));
        }
    }

    [Fact]
    public async Task RowsThenCount_ReturnsBoth_InSyncAndAsyncReads()
    {
        var mapper = BuildMapper();

        await using (var session = mapper.CreateSqlMapSession())
        {
            await session.OpenConnectionAsync();

            AssertRowThenCount(mapper.QueryForList<object>("ColumnChange.SelectWithCount", Original, session));
            AssertRowThenCount(await mapper.QueryForListAsync<object>("ColumnChange.SelectWithCount", Original, session));

            var filled = new List<object>();
            await mapper.QueryForListAsync("ColumnChange.SelectWithCount", Original, filled, session);
            AssertRowThenCount(filled);

            AssertRowThenCount(await mapper.QueryWithRowDelegateAsync<object>("ColumnChange.SelectWithCount", Original, (row, _, list) => list.Add(row), session));
        }

        static void AssertRowThenCount(IList<object> items) =>
            Assert.Collection(items, x => AssertRow(Assert.IsType<ColumnChangeRow>(x), 10), x => Assert.Equal(5, x));
    }

    [Fact]
    public async Task LaterRows_KeepTheirColumns_WhenAnotherRequestReadsNewColumns()
    {
        var mapper = BuildMapper();
        string twoRows = $"{Original} union all {Original}";

        await using (var session = mapper.CreateSqlMapSession())
        await using (var otherSession = mapper.CreateSqlMapSession())
        {
            await session.OpenConnectionAsync();
            await otherSession.OpenConnectionAsync();

            RowDelegate<ColumnChangeRow> readNewColumns = (row, _, list) =>
            {
                list.Add((ColumnChangeRow)row);
                AssertRow(Assert.Single(mapper.QueryForList<ColumnChangeRow>("ColumnChange.Select", Dropped, otherSession)), 0);
            };

            var rows = mapper.QueryWithRowDelegate<ColumnChangeRow>("ColumnChange.Select", twoRows, readNewColumns, session);
            Assert.Collection(rows, x => AssertRow(x, 10), x => AssertRow(x, 10));

            rows = await mapper.QueryWithRowDelegateAsync<ColumnChangeRow>("ColumnChange.Select", twoRows, readNewColumns, session);
            Assert.Collection(rows, x => AssertRow(x, 10), x => AssertRow(x, 10));
        }
    }

    [Fact]
    public async Task ConcurrentReads_StayCorrect_WhileTheColumnsAlternate()
    {
        var mapper = BuildMapper();

        await Task.WhenAll(Enumerable.Range(0, 8).Select(worker => Task.Run(async () =>
        {
            await using (var session = mapper.CreateSqlMapSession())
            {
                await session.OpenConnectionAsync();

                for (var i = 0; i < 200; i++)
                {
                    bool dropped = (worker + i) % 2 == 0;
                    string sql = dropped ? Dropped : Original;
                    var rows = await mapper.QueryForListAsync<ColumnChangeRow>("ColumnChange.Select", $"{sql} union all {sql}", session);

                    Assert.Equal(2, rows.Count);
                    foreach (var row in rows) AssertRow(row, dropped ? 0 : 10);
                }
            }
        })));
    }
}
