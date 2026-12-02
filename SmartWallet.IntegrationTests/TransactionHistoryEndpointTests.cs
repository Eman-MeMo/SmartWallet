using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using SmartWallet.Domain.Enums;
using static SmartWallet.IntegrationTests.HistoryTestData;
using static SmartWallet.IntegrationTests.WalletApiTestHelper;

namespace SmartWallet.IntegrationTests;

public class TransactionHistoryEndpointTests
{
    private const string ListUrl = "/api/wallet/transactions";
    private const string Alice = "a@example.com";
    private const string Bob = "b@example.com";

    private static readonly DateTime Base = new(2026, 11, 1, 0, 0, 0, DateTimeKind.Utc);

    private static string Iso(DateTime utc)
        => Uri.EscapeDataString(utc.ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture));

    private static async Task<JsonElement> GetJsonAsync(HttpClient client, string url, HttpStatusCode expected = HttpStatusCode.OK)
    {
        var response = await client.GetAsync(url);
        Assert.Equal(expected, response.StatusCode);
        return await response.Content.ReadFromJsonAsync<JsonElement>();
    }

    private static string[] References(JsonElement page)
        => page.GetProperty("items").EnumerateArray().Select(i => i.GetProperty("referenceNumber").GetString()!).ToArray();

    private static async Task<string> DepositAsync(HttpClient client, decimal amount, string key, string? description = null)
    {
        var response = await PostAsync(client, "/api/wallet/deposit", Body(amount, description), key);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("referenceNumber").GetString()!;
    }

    private static async Task<string> WithdrawAsync(HttpClient client, decimal amount, string key)
    {
        var response = await PostAsync(client, "/api/wallet/withdraw", Body(amount), key);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("referenceNumber").GetString()!;
    }

    // ------------------------------------------------------------ authentication and basics

    [Fact]
    public async Task History_and_details_require_authentication()
    {
        await using var app = await TestApp.CreateAsync();
        using var client = app.Factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });

        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync(ListUrl)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync($"{ListUrl}/TXN-1")).StatusCode);
    }

    [Fact]
    public async Task A_new_user_gets_an_empty_first_page_with_defaults()
    {
        await using var app = await TestApp.CreateAsync();
        using var client = await AuthTestHelper.CreateLoggedInClientAsync(app, Alice);

        var response = await client.GetAsync(ListUrl);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("no-store", response.Headers.CacheControl?.ToString());
        var json = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Empty(json.GetProperty("items").EnumerateArray());
        Assert.Equal(1, json.GetProperty("page").GetInt32());
        Assert.Equal(20, json.GetProperty("pageSize").GetInt32());
        Assert.Equal(0, json.GetProperty("totalCount").GetInt32());
        Assert.Equal(0, json.GetProperty("totalPages").GetInt32());
    }

    [Fact]
    public async Task Deposit_and_withdrawal_appear_newest_first_with_direction_and_balance()
    {
        await using var app = await TestApp.CreateAsync();
        using var client = await AuthTestHelper.CreateLoggedInClientAsync(app, Alice);
        var depositRef = await DepositAsync(client, 100m, "d1", "Salary");
        var withdrawRef = await WithdrawAsync(client, 30m, "w1");

        var json = await GetJsonAsync(client, ListUrl);

        Assert.Equal(new[] { withdrawRef, depositRef }, References(json));
        Assert.Equal(2, json.GetProperty("totalCount").GetInt32());

        var items = json.GetProperty("items").EnumerateArray().ToArray();
        Assert.Equal("Withdrawal", items[0].GetProperty("type").GetString());
        Assert.Equal("Debit", items[0].GetProperty("direction").GetString());
        Assert.Equal(30m, items[0].GetProperty("amount").GetDecimal());
        Assert.Equal(70m, items[0].GetProperty("balanceAfter").GetDecimal());
        Assert.Equal(JsonValueKind.Null, items[0].GetProperty("counterparty").ValueKind);

        Assert.Equal("Deposit", items[1].GetProperty("type").GetString());
        Assert.Equal("Credit", items[1].GetProperty("direction").GetString());
        Assert.Equal(100m, items[1].GetProperty("amount").GetDecimal());
        Assert.Equal(100m, items[1].GetProperty("balanceAfter").GetDecimal());
        Assert.Equal("Salary", items[1].GetProperty("description").GetString());
        Assert.Equal("Completed", items[1].GetProperty("status").GetString());
        Assert.Equal("EGP", items[1].GetProperty("currencyCode").GetString());
    }

    [Fact]
    public async Task A_rejected_operation_leaves_no_history_entry()
    {
        await using var app = await TestApp.CreateAsync();
        using var client = await AuthTestHelper.CreateLoggedInClientAsync(app, Alice);
        await DepositAsync(client, 50m, "d1");

        var rejected = await PostAsync(client, "/api/wallet/withdraw", Body(500m), "w1"); // insufficient balance

        Assert.Equal(HttpStatusCode.UnprocessableEntity, rejected.StatusCode);
        Assert.Equal(1, (await GetJsonAsync(client, ListUrl)).GetProperty("totalCount").GetInt32());
    }

    [Fact]
    public async Task Items_expose_only_safe_fields()
    {
        await using var app = await TestApp.CreateAsync();
        using var client = await AuthTestHelper.CreateLoggedInClientAsync(app, Alice);
        var reference = await DepositAsync(client, 10m, "d1");

        var list = await GetJsonAsync(client, ListUrl);
        var details = await GetJsonAsync(client, $"{ListUrl}/{reference}");

        var itemFields = new[] { "referenceNumber", "type", "status", "direction", "amount", "currencyCode", "balanceAfter", "counterparty", "description", "createdAt" };
        Assert.Equal(itemFields.Order(), list.GetProperty("items")[0].EnumerateObject().Select(p => p.Name).Order());
        Assert.Equal(itemFields.Append("processedAt").Order(), details.EnumerateObject().Select(p => p.Name).Order());
    }

    // ------------------------------------------------------------ isolation between users

    [Fact]
    public async Task Each_user_only_sees_their_own_transactions()
    {
        await using var app = await TestApp.CreateAsync();
        using var alice = await AuthTestHelper.CreateLoggedInClientAsync(app, Alice, "01234567890");
        using var bob = await AuthTestHelper.CreateLoggedInClientAsync(app, Bob, "01234567891");
        var aliceRef = await DepositAsync(alice, 10m, "a1");
        var bobRef = await DepositAsync(bob, 20m, "b1");

        var aliceList = await GetJsonAsync(alice, ListUrl);
        var bobList = await GetJsonAsync(bob, ListUrl);

        Assert.Equal(new[] { aliceRef }, References(aliceList));
        Assert.Equal(new[] { bobRef }, References(bobList));
        Assert.Equal(1, aliceList.GetProperty("totalCount").GetInt32());
        Assert.Equal(10m, aliceList.GetProperty("items")[0].GetProperty("amount").GetDecimal());
        Assert.Equal(20m, bobList.GetProperty("items")[0].GetProperty("amount").GetDecimal());
    }

    [Fact]
    public async Task A_transfer_shows_for_both_users_with_opposite_directions_and_a_masked_counterparty()
    {
        await using var app = await TestApp.CreateAsync();
        using var alice = await AuthTestHelper.CreateLoggedInClientAsync(app, Alice, "01234567890");
        using var bob = await AuthTestHelper.CreateLoggedInClientAsync(app, Bob, "01234567891");
        await SetBalanceAsync(app, Alice, 500m);
        await SetBalanceAsync(app, Bob, 100m);

        var transfer = await PostAsync(alice, "/api/wallet/transfer",
            System.Text.Json.JsonSerializer.Serialize(new { recipientEmail = Bob, amount = 120m }), "t1");
        Assert.Equal(HttpStatusCode.Created, transfer.StatusCode);
        var reference = (await transfer.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("referenceNumber").GetString()!;

        var aliceItem = (await GetJsonAsync(alice, ListUrl)).GetProperty("items")[0];
        var bobItem = (await GetJsonAsync(bob, ListUrl)).GetProperty("items")[0];

        Assert.Equal(reference, aliceItem.GetProperty("referenceNumber").GetString());
        Assert.Equal("Transfer", aliceItem.GetProperty("type").GetString());
        Assert.Equal("Debit", aliceItem.GetProperty("direction").GetString());
        Assert.Equal(380m, aliceItem.GetProperty("balanceAfter").GetDecimal());
        Assert.Equal("b***@example.com", aliceItem.GetProperty("counterparty").GetString());

        Assert.Equal(reference, bobItem.GetProperty("referenceNumber").GetString());
        Assert.Equal("Credit", bobItem.GetProperty("direction").GetString());
        Assert.Equal(220m, bobItem.GetProperty("balanceAfter").GetDecimal());
        Assert.Equal("a***@example.com", bobItem.GetProperty("counterparty").GetString());

        // Both can open the details of the same transfer, each from their own point of view.
        var aliceDetails = await GetJsonAsync(alice, $"{ListUrl}/{reference}");
        var bobDetails = await GetJsonAsync(bob, $"{ListUrl}/{reference}");
        Assert.Equal("Debit", aliceDetails.GetProperty("direction").GetString());
        Assert.Equal("Credit", bobDetails.GetProperty("direction").GetString());
    }

    [Fact]
    public async Task Frozen_wallet_history_is_still_readable()
    {
        await using var app = await TestApp.CreateAsync();
        using var client = await AuthTestHelper.CreateLoggedInClientAsync(app, Alice);
        await SeedTransactionAsync(app, Alice, TransactionType.Deposit, 10m, Base);
        await using (var db = app.Db.CreateContext())
        {
            (await db.Wallet.SingleAsync()).Status = WalletStatus.Frozen;
            await db.SaveChangesAsync();
        }

        Assert.Equal(1, (await GetJsonAsync(client, ListUrl)).GetProperty("totalCount").GetInt32());
    }

    [Fact]
    public async Task A_user_without_a_wallet_gets_404()
    {
        await using var app = await TestApp.CreateAsync();
        using var client = await AuthTestHelper.CreateLoggedInClientAsync(app, Alice);
        await using (var db = app.Db.CreateContext())
        {
            db.Wallet.Remove(await db.Wallet.SingleAsync());
            await db.SaveChangesAsync();
        }

        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync(ListUrl)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"{ListUrl}/TXN-1")).StatusCode);
    }

    // ------------------------------------------------------------ pagination

    [Fact]
    public async Task Pages_are_contiguous_ordered_newest_first_and_never_repeat_or_skip()
    {
        await using var app = await TestApp.CreateAsync();
        using var client = await AuthTestHelper.CreateLoggedInClientAsync(app, Alice);
        var seeded = new List<string>();
        for (var i = 0; i < 25; i++)
            seeded.Add(await SeedTransactionAsync(app, Alice, TransactionType.Deposit, 10m + i, Base.AddMinutes(i)));
        var newestFirst = Enumerable.Reverse(seeded).ToArray();

        var page1 = await GetJsonAsync(client, $"{ListUrl}?page=1&pageSize=10");
        var page2 = await GetJsonAsync(client, $"{ListUrl}?page=2&pageSize=10");
        var page3 = await GetJsonAsync(client, $"{ListUrl}?page=3&pageSize=10");
        var page4 = await GetJsonAsync(client, $"{ListUrl}?page=4&pageSize=10");

        Assert.Equal(newestFirst[..10], References(page1));
        Assert.Equal(newestFirst[10..20], References(page2));
        Assert.Equal(newestFirst[20..], References(page3));
        Assert.Equal(5, References(page3).Length);
        Assert.Empty(References(page4)); // past the end: an empty page, not an error
        foreach (var page in new[] { page1, page2, page3, page4 })
        {
            Assert.Equal(25, page.GetProperty("totalCount").GetInt32());
            Assert.Equal(3, page.GetProperty("totalPages").GetInt32());
        }
        Assert.Equal(4, page4.GetProperty("page").GetInt32());
        Assert.Equal(seeded.Order(), References(page1).Concat(References(page2)).Concat(References(page3)).Order());
    }

    [Fact]
    public async Task The_default_page_size_is_20()
    {
        await using var app = await TestApp.CreateAsync();
        using var client = await AuthTestHelper.CreateLoggedInClientAsync(app, Alice);
        for (var i = 0; i < 25; i++)
            await SeedTransactionAsync(app, Alice, TransactionType.Deposit, 10m, Base.AddMinutes(i));

        var json = await GetJsonAsync(client, ListUrl);

        Assert.Equal(20, References(json).Length);
        Assert.Equal(20, json.GetProperty("pageSize").GetInt32());
        Assert.Equal(2, json.GetProperty("totalPages").GetInt32());
    }

    [Fact]
    public async Task Rows_created_at_the_same_instant_are_ordered_by_id_so_paging_is_stable()
    {
        await using var app = await TestApp.CreateAsync();
        using var client = await AuthTestHelper.CreateLoggedInClientAsync(app, Alice);
        var first = await SeedTransactionAsync(app, Alice, TransactionType.Deposit, 10m, Base);
        var second = await SeedTransactionAsync(app, Alice, TransactionType.Deposit, 20m, Base);
        var third = await SeedTransactionAsync(app, Alice, TransactionType.Deposit, 30m, Base);

        var all = await GetJsonAsync(client, ListUrl);
        var page1 = await GetJsonAsync(client, $"{ListUrl}?page=1&pageSize=1");
        var page2 = await GetJsonAsync(client, $"{ListUrl}?page=2&pageSize=1");
        var page3 = await GetJsonAsync(client, $"{ListUrl}?page=3&pageSize=1");

        Assert.Equal(new[] { third, second, first }, References(all)); // highest id first
        Assert.Equal(new[] { third }, References(page1));
        Assert.Equal(new[] { second }, References(page2));
        Assert.Equal(new[] { first }, References(page3));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(100)]
    public async Task Boundary_page_sizes_are_accepted(int pageSize)
    {
        await using var app = await TestApp.CreateAsync();
        using var client = await AuthTestHelper.CreateLoggedInClientAsync(app, Alice);

        var json = await GetJsonAsync(client, $"{ListUrl}?pageSize={pageSize}");

        Assert.Equal(pageSize, json.GetProperty("pageSize").GetInt32());
    }

    // ------------------------------------------------------------ filters

    /// <summary>Deposits at +0h..+4h (amounts 10..50) and withdrawals at +1h30 and +2h30.</summary>
    private static async Task<(string[] Deposits, string[] Withdrawals)> SeedMixedAsync(TestApp app)
    {
        var deposits = new List<string>();
        for (var hour = 0; hour <= 4; hour++)
            deposits.Add(await SeedTransactionAsync(app, Alice, TransactionType.Deposit, 10m * (hour + 1), Base.AddHours(hour)));
        var withdrawals = new[]
        {
            await SeedTransactionAsync(app, Alice, TransactionType.Withdrawal, 5m, Base.AddMinutes(90)),
            await SeedTransactionAsync(app, Alice, TransactionType.Withdrawal, 6m, Base.AddMinutes(150))
        };
        return (deposits.ToArray(), withdrawals);
    }

    [Theory]
    [InlineData("Deposit")]
    [InlineData("deposit")]
    [InlineData("DEPOSIT")]
    public async Task Filter_by_type_ignores_case(string type)
    {
        await using var app = await TestApp.CreateAsync();
        using var client = await AuthTestHelper.CreateLoggedInClientAsync(app, Alice);
        var (deposits, _) = await SeedMixedAsync(app);

        var json = await GetJsonAsync(client, $"{ListUrl}?type={type}");

        Assert.Equal(Enumerable.Reverse(deposits).ToArray(), References(json));
        Assert.Equal(5, json.GetProperty("totalCount").GetInt32());
    }

    [Fact]
    public async Task Filter_by_withdrawal_type_returns_only_withdrawals()
    {
        await using var app = await TestApp.CreateAsync();
        using var client = await AuthTestHelper.CreateLoggedInClientAsync(app, Alice);
        var (_, withdrawals) = await SeedMixedAsync(app);

        var json = await GetJsonAsync(client, $"{ListUrl}?type=Withdrawal");

        Assert.Equal(new[] { withdrawals[1], withdrawals[0] }, References(json));
        Assert.All(json.GetProperty("items").EnumerateArray(), i => Assert.Equal("Debit", i.GetProperty("direction").GetString()));
    }

    [Fact]
    public async Task Filter_by_status_returns_only_that_status()
    {
        await using var app = await TestApp.CreateAsync();
        using var client = await AuthTestHelper.CreateLoggedInClientAsync(app, Alice);
        var other = Enum.GetValues<TransacStatus>().First(s => s != TransacStatus.Completed);
        var done1 = await SeedTransactionAsync(app, Alice, TransactionType.Deposit, 10m, Base);
        var done2 = await SeedTransactionAsync(app, Alice, TransactionType.Deposit, 20m, Base.AddMinutes(1));
        var odd = await SeedTransactionAsync(app, Alice, TransactionType.Deposit, 30m, Base.AddMinutes(2), other);

        var completed = await GetJsonAsync(client, $"{ListUrl}?status=Completed");
        var unusual = await GetJsonAsync(client, $"{ListUrl}?status={other}");

        Assert.Equal(new[] { done2, done1 }, References(completed));
        Assert.Equal(new[] { odd }, References(unusual));
        Assert.Equal(other.ToString(), unusual.GetProperty("items")[0].GetProperty("status").GetString());
    }

    [Fact]
    public async Task Date_range_includes_from_and_excludes_to()
    {
        await using var app = await TestApp.CreateAsync();
        using var client = await AuthTestHelper.CreateLoggedInClientAsync(app, Alice);
        var (deposits, withdrawals) = await SeedMixedAsync(app);

        // [+1h, +3h): the +1h row is in (from is inclusive), the +3h row is out (to is exclusive).
        var json = await GetJsonAsync(client, $"{ListUrl}?from={Iso(Base.AddHours(1))}&to={Iso(Base.AddHours(3))}");

        Assert.Equal(
            new[] { withdrawals[1], deposits[2], withdrawals[0], deposits[1] }, // +2h30, +2h, +1h30, +1h
            References(json));
        Assert.Equal(4, json.GetProperty("totalCount").GetInt32());
    }

    [Fact]
    public async Task Open_ended_ranges_work_with_only_from_or_only_to()
    {
        await using var app = await TestApp.CreateAsync();
        using var client = await AuthTestHelper.CreateLoggedInClientAsync(app, Alice);
        var (deposits, withdrawals) = await SeedMixedAsync(app);

        var onlyFrom = await GetJsonAsync(client, $"{ListUrl}?from={Iso(Base.AddHours(3))}");
        var onlyTo = await GetJsonAsync(client, $"{ListUrl}?to={Iso(Base.AddHours(1))}");

        Assert.Equal(new[] { deposits[4], deposits[3] }, References(onlyFrom));
        Assert.Equal(new[] { deposits[0] }, References(onlyTo));
    }

    [Fact]
    public async Task A_date_only_to_value_is_midnight_UTC_exclusive()
    {
        await using var app = await TestApp.CreateAsync();
        using var client = await AuthTestHelper.CreateLoggedInClientAsync(app, Alice);
        var (deposits, _) = await SeedMixedAsync(app); // one row exactly at 2026-11-01T00:00:00Z

        var upToMidnight = await GetJsonAsync(client, $"{ListUrl}?to=2026-11-01");
        var fromMidnight = await GetJsonAsync(client, $"{ListUrl}?from=2026-11-01&to=2026-11-02");

        Assert.Empty(References(upToMidnight)); // the row at exactly 00:00 is excluded
        Assert.Equal(7, fromMidnight.GetProperty("totalCount").GetInt32());
        Assert.Contains(deposits[0], References(fromMidnight));
    }

    [Fact]
    public async Task Filters_combine()
    {
        await using var app = await TestApp.CreateAsync();
        using var client = await AuthTestHelper.CreateLoggedInClientAsync(app, Alice);
        var (deposits, _) = await SeedMixedAsync(app);

        var json = await GetJsonAsync(client,
            $"{ListUrl}?type=Deposit&status=Completed&from={Iso(Base.AddHours(1))}&to={Iso(Base.AddHours(3))}");

        Assert.Equal(new[] { deposits[2], deposits[1] }, References(json));
    }

    [Fact]
    public async Task Filters_and_totals_only_count_the_callers_own_transactions()
    {
        await using var app = await TestApp.CreateAsync();
        using var alice = await AuthTestHelper.CreateLoggedInClientAsync(app, Alice, "01234567890");
        using var bob = await AuthTestHelper.CreateLoggedInClientAsync(app, Bob, "01234567891");
        await SeedTransactionAsync(app, Alice, TransactionType.Deposit, 10m, Base);
        await SeedTransactionAsync(app, Bob, TransactionType.Deposit, 20m, Base);
        await SeedTransactionAsync(app, Bob, TransactionType.Deposit, 30m, Base.AddMinutes(1));

        var json = await GetJsonAsync(alice, $"{ListUrl}?type=Deposit");

        Assert.Equal(1, json.GetProperty("totalCount").GetInt32());
        Assert.Equal(1, References(json).Length);
    }

    // ------------------------------------------------------------ invalid input

    [Theory]
    [InlineData("page=0")]
    [InlineData("page=-1")]
    [InlineData("page=100001")]
    [InlineData("page=abc")]
    [InlineData("pageSize=0")]
    [InlineData("pageSize=-5")]
    [InlineData("pageSize=101")]
    [InlineData("pageSize=abc")]
    [InlineData("type=foo")]
    [InlineData("type=1")]
    [InlineData("type=99")]
    [InlineData("status=foo")]
    [InlineData("status=0")]
    [InlineData("from=not-a-date")]
    [InlineData("to=2026-13-45")]
    [InlineData("from=01/12/2026")]
    [InlineData("from=2026-12-02&to=2026-12-01")]
    [InlineData("from=2026-12-01&to=2026-12-01")]
    public async Task Invalid_query_values_return_400(string query)
    {
        await using var app = await TestApp.CreateAsync();
        using var client = await AuthTestHelper.CreateLoggedInClientAsync(app, Alice);

        Assert.Equal(HttpStatusCode.BadRequest, (await client.GetAsync($"{ListUrl}?{query}")).StatusCode);
    }

    // ------------------------------------------------------------ details

    [Fact]
    public async Task Details_of_my_own_transaction_are_returned()
    {
        await using var app = await TestApp.CreateAsync();
        using var client = await AuthTestHelper.CreateLoggedInClientAsync(app, Alice);
        var reference = await DepositAsync(client, 75.50m, "d1", "Birthday");

        var response = await client.GetAsync($"{ListUrl}/{reference}");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("no-store", response.Headers.CacheControl?.ToString());
        var json = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(reference, json.GetProperty("referenceNumber").GetString());
        Assert.Equal("Deposit", json.GetProperty("type").GetString());
        Assert.Equal("Completed", json.GetProperty("status").GetString());
        Assert.Equal("Credit", json.GetProperty("direction").GetString());
        Assert.Equal(75.50m, json.GetProperty("amount").GetDecimal());
        Assert.Equal("EGP", json.GetProperty("currencyCode").GetString());
        Assert.Equal(75.50m, json.GetProperty("balanceAfter").GetDecimal());
        Assert.Equal(JsonValueKind.Null, json.GetProperty("counterparty").ValueKind);
        Assert.Equal("Birthday", json.GetProperty("description").GetString());
        Assert.NotEqual(JsonValueKind.Null, json.GetProperty("processedAt").ValueKind);
        Assert.True(json.GetProperty("createdAt").GetDateTime() > Base);
    }

    [Fact]
    public async Task Someone_elses_transaction_looks_exactly_like_one_that_does_not_exist()
    {
        await using var app = await TestApp.CreateAsync();
        using var alice = await AuthTestHelper.CreateLoggedInClientAsync(app, Alice, "01234567890");
        using var bob = await AuthTestHelper.CreateLoggedInClientAsync(app, Bob, "01234567891");
        var bobRef = await DepositAsync(bob, 20m, "b1");

        var someoneElses = await alice.GetAsync($"{ListUrl}/{bobRef}");
        var unknown = await alice.GetAsync($"{ListUrl}/TXN-20261201-000000000000");

        Assert.Equal(HttpStatusCode.NotFound, someoneElses.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, unknown.StatusCode);
        var someoneElsesBody = await someoneElses.Content.ReadFromJsonAsync<JsonElement>();
        var unknownBody = await unknown.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(unknownBody.GetProperty("title").GetString(), someoneElsesBody.GetProperty("title").GetString());
        Assert.Equal(unknownBody.GetProperty("detail").GetString(), someoneElsesBody.GetProperty("detail").GetString());
    }

    [Fact]
    public async Task A_reference_that_is_too_long_is_not_found()
    {
        await using var app = await TestApp.CreateAsync();
        using var client = await AuthTestHelper.CreateLoggedInClientAsync(app, Alice);

        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"{ListUrl}/{new string('X', 41)}")).StatusCode);
    }
    // ------------------------------------------------------------ filters in pairs

    [Fact]
    public async Task Type_combines_with_from_to_and_status_and_each_pair_works()
    {
        await using var app = await TestApp.CreateAsync();
        using var client = await AuthTestHelper.CreateLoggedInClientAsync(app, Alice);
        var (d, w) = await SeedMixedAsync(app);
        // Newest first: d4 (+4h), d3 (+3h), w1 (+2h30), d2 (+2h), w0 (+1h30), d1 (+1h), d0 (+0h)

        async Task<string[]> Query(string query) => References(await GetJsonAsync(client, $"{ListUrl}?{query}"));

        Assert.Equal(new[] { d[4], d[3], d[2] }, await Query($"type=Deposit&from={Iso(Base.AddHours(2))}"));
        Assert.Equal(new[] { d[1], d[0] }, await Query($"type=Deposit&to={Iso(Base.AddHours(2))}")); // to is exclusive: +2h is out
        Assert.Equal(new[] { d[2], d[1] }, await Query($"type=Deposit&from={Iso(Base.AddHours(1))}&to={Iso(Base.AddHours(3))}"));
        Assert.Equal(new[] { w[0] }, await Query($"type=Withdrawal&from={Iso(Base.AddHours(1))}&to={Iso(Base.AddHours(2))}"));
        Assert.Empty(await Query($"type=Withdrawal&from={Iso(Base.AddHours(3))}"));
        Assert.Equal(new[] { w[1], w[0] }, await Query("type=Withdrawal&status=Completed"));
        Assert.Equal(new[] { d[2], w[0] },
            await Query($"status=Completed&from={Iso(Base.AddMinutes(90))}&to={Iso(Base.AddMinutes(150))}")); // +1h30 in, +2h30 out
    }

    // ------------------------------------------------------------ UTC handling at the API

    [Fact]
    public async Task Dates_with_an_offset_or_without_one_are_read_as_utc()
    {
        await using var app = await TestApp.CreateAsync();
        using var client = await AuthTestHelper.CreateLoggedInClientAsync(app, Alice);
        var (d, _) = await SeedMixedAsync(app); // d[0] is exactly 2026-11-01T00:00:00Z

        async Task<string[]> Query(string from) => References(await GetJsonAsync(client, $"{ListUrl}?type=Deposit&from={Uri.EscapeDataString(from)}"));

        // 02:00 at +02:00 is exactly midnight UTC: from is inclusive, one second later excludes it.
        Assert.Contains(d[0], await Query("2026-11-01T02:00:00+02:00"));
        Assert.DoesNotContain(d[0], await Query("2026-11-01T02:00:01+02:00"));
        // No offset means UTC.
        Assert.Contains(d[0], await Query("2026-11-01T00:00:00"));
        Assert.DoesNotContain(d[0], await Query("2026-11-01T00:00:01"));
        // Offset in the other direction: 00:00 at -02:00 is 02:00 UTC, so +0h and +1h are out and +2h is in.
        Assert.Equal(new[] { d[4], d[3], d[2] }, await Query("2026-11-01T00:00:00-02:00"));
    }

    // ------------------------------------------------------------ page size 100 on real data

    [Fact]
    public async Task A_page_size_of_100_returns_100_rows_and_the_rest_goes_to_page_2()
    {
        await using var app = await TestApp.CreateAsync();
        using var client = await AuthTestHelper.CreateLoggedInClientAsync(app, Alice);
        var seeded = new List<string>();
        for (var i = 0; i < 101; i++)
            seeded.Add(await SeedTransactionAsync(app, Alice, TransactionType.Deposit, 10m, Base.AddMinutes(i)));

        var page1 = await GetJsonAsync(client, $"{ListUrl}?pageSize=100");
        var page2 = await GetJsonAsync(client, $"{ListUrl}?pageSize=100&page=2");

        Assert.Equal(100, References(page1).Length);
        Assert.Equal(101, page1.GetProperty("totalCount").GetInt32());
        Assert.Equal(2, page1.GetProperty("totalPages").GetInt32());
        Assert.Equal(new[] { seeded[0] }, References(page2)); // the oldest one
        Assert.Equal(HttpStatusCode.BadRequest, (await client.GetAsync($"{ListUrl}?pageSize=101")).StatusCode);
    }

    // ------------------------------------------------------------ a third user

    [Fact]
    public async Task A_third_user_cannot_see_a_transfer_between_two_other_users()
    {
        await using var app = await TestApp.CreateAsync();
        using var alice = await AuthTestHelper.CreateLoggedInClientAsync(app, Alice, "01234567890");
        using var bob = await AuthTestHelper.CreateLoggedInClientAsync(app, Bob, "01234567891");
        using var carol = await AuthTestHelper.CreateLoggedInClientAsync(app, "c@example.com", "01234567892");
        await SetBalanceAsync(app, Alice, 500m);

        var transfer = await PostAsync(alice, "/api/wallet/transfer",
            System.Text.Json.JsonSerializer.Serialize(new { recipientEmail = Bob, amount = 100m }), "t1");
        Assert.Equal(HttpStatusCode.Created, transfer.StatusCode);
        var reference = (await transfer.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("referenceNumber").GetString()!;

        // The two parties can open it; a third user gets the same 404 as for a reference that does not exist.
        Assert.Equal(HttpStatusCode.OK, (await alice.GetAsync($"{ListUrl}/{reference}")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await bob.GetAsync($"{ListUrl}/{reference}")).StatusCode);
        var denied = await carol.GetAsync($"{ListUrl}/{reference}");
        var unknown = await carol.GetAsync($"{ListUrl}/TXN-20261201-000000000000");
        Assert.Equal(HttpStatusCode.NotFound, denied.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, unknown.StatusCode);
        Assert.Equal(
            (await unknown.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("detail").GetString(),
            (await denied.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("detail").GetString());

        // And it does not show in her list either.
        Assert.Equal(0, (await GetJsonAsync(carol, ListUrl)).GetProperty("totalCount").GetInt32());
    }
}