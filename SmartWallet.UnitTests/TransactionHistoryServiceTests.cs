using SmartWallet.Application.Abstractions.Repositories;
using SmartWallet.Application.DTOs.TransactionHistory;
using SmartWallet.Application.DTOs.Transactions;
using SmartWallet.Application.Exceptions;
using SmartWallet.Application.Services;
using SmartWallet.Domain.Entities;
using SmartWallet.Domain.Enums;
using SmartWallet.UnitTests.TestDoubles;
using System.Globalization;

namespace SmartWallet.UnitTests;

public class TransactionHistoryServiceTests
{
    private static readonly DateTime Created = new(2026, 11, 30, 9, 0, 0, DateTimeKind.Unspecified); // what a database returns

    private sealed class Setup
    {
        public FakeCurrentUser User { get; } = new();
        public FakeUnitOfWork Uow { get; } = new();
        public Wallet WalletEntity { get; }
        public TransactionHistoryService Service { get; }

        public Setup()
        {
            WalletEntity = new Wallet { Id = 7, UserId = User.UserId, CurrencyId = 1 };
            Uow.WalletRepository.Stored = WalletEntity;
            Service = new TransactionHistoryService(Uow, User);
        }
    }

    private static TransactionHistoryRow Row(
        string reference = "TXN-1",
        LedgerEntryDirection direction = LedgerEntryDirection.Credit,
        string? counterparty = null,
        decimal? balanceAfter = 100m)
        => new(reference, TransactionType.Deposit, TransacStatus.Completed, 100m, "EGP", "note",
               Created, Created, direction, balanceAfter, counterparty);

    private static TransactionHistoryQueryDto Q(
        string? type = null, string? status = null, string? from = null, string? to = null, int? page = null, int? pageSize = null)
        => new() { Type = type, Status = status, From = from, To = to, Page = page, PageSize = pageSize };

    // ---------------------------------------------------------------- history

    [Fact]
    public async Task Defaults_are_page_1_size_20_with_no_filter_for_the_current_users_wallet()
    {
        var setup = new Setup();

        var result = await setup.Service.GetHistoryAsync(Q());

        var call = setup.Uow.TransactionRepository.LastHistoryCall!.Value;
        Assert.Equal(7, call.WalletId);
        Assert.Equal(1, call.Page);
        Assert.Equal(20, call.PageSize);
        Assert.Equal(new TransactionFilter(null, null, null, null), call.Filter);
        Assert.Equal(1, result.Page);
        Assert.Equal(20, result.PageSize);
    }

    [Fact]
    public async Task Rows_are_mapped_and_the_counterparty_is_masked()
    {
        var setup = new Setup();
        setup.Uow.TransactionRepository.PageToReturn = new TransactionHistoryPage(
            [
                Row("TXN-OUT", LedgerEntryDirection.Debit, counterparty: "bob@example.com", balanceAfter: 60m),
                Row("TXN-DEP", LedgerEntryDirection.Credit, counterparty: null, balanceAfter: null)
            ], 2);

        var result = await setup.Service.GetHistoryAsync(Q());

        Assert.Equal(2, result.Items.Count);
        var outgoing = result.Items[0];
        Assert.Equal("TXN-OUT", outgoing.ReferenceNumber);
        Assert.Equal("Deposit", outgoing.Type);
        Assert.Equal("Completed", outgoing.Status);
        Assert.Equal("Debit", outgoing.Direction);
        Assert.Equal(100m, outgoing.Amount);
        Assert.Equal("EGP", outgoing.CurrencyCode);
        Assert.Equal(60m, outgoing.BalanceAfter);
        Assert.Equal("b***@example.com", outgoing.Counterparty);
        Assert.Equal("note", outgoing.Description);
        Assert.Equal(DateTimeKind.Utc, outgoing.CreatedAt.Kind);

        var deposit = result.Items[1];
        Assert.Equal("Credit", deposit.Direction);
        Assert.Null(deposit.Counterparty);
        Assert.Null(deposit.BalanceAfter);
    }

    [Theory]
    [InlineData(0, 20, 0)]
    [InlineData(1, 20, 1)]
    [InlineData(20, 20, 1)]
    [InlineData(21, 20, 2)]
    [InlineData(25, 10, 3)]
    public async Task Total_pages_is_computed_from_the_total_count(int total, int pageSize, int expectedPages)
    {
        var setup = new Setup();
        setup.Uow.TransactionRepository.PageToReturn = new TransactionHistoryPage([], total);

        var result = await setup.Service.GetHistoryAsync(Q(pageSize: pageSize));

        Assert.Equal(total, result.TotalCount);
        Assert.Equal(expectedPages, result.TotalPages);
    }

    [Theory]
    [InlineData("deposit", "completed")]
    [InlineData("DEPOSIT", "COMPLETED")]
    [InlineData(" Deposit ", " Completed ")]
    public async Task Type_and_status_are_matched_by_name_ignoring_case_and_spaces(string type, string status)
    {
        var setup = new Setup();

        await setup.Service.GetHistoryAsync(Q(type: type, status: status));

        var filter = setup.Uow.TransactionRepository.LastHistoryCall!.Value.Filter;
        Assert.Equal(TransactionType.Deposit, filter.Type);
        Assert.Equal(TransacStatus.Completed, filter.Status);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public async Task Blank_filters_mean_no_filter(string blank)
    {
        var setup = new Setup();

        await setup.Service.GetHistoryAsync(Q(type: blank, status: blank, from: blank, to: blank));

        Assert.Equal(new TransactionFilter(null, null, null, null), setup.Uow.TransactionRepository.LastHistoryCall!.Value.Filter);
    }

    [Theory]
    [InlineData("2026-11-01", "2026-11-01T00:00:00Z")]
    [InlineData("2026-11-01T10:30:00Z", "2026-11-01T10:30:00Z")]
    [InlineData("2026-11-01T12:30:00+02:00", "2026-11-01T10:30:00Z")]
    [InlineData("2026-11-01T10:30:00", "2026-11-01T10:30:00Z")]
    public async Task Dates_are_read_as_iso_8601_and_converted_to_utc(string input, string expectedUtc)
    {
        var setup = new Setup();
        var expected = DateTime.Parse(expectedUtc, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal);

        await setup.Service.GetHistoryAsync(Q(from: input));

        var from = setup.Uow.TransactionRepository.LastHistoryCall!.Value.Filter.FromUtc;
        Assert.Equal(expected, from);
        Assert.Equal(DateTimeKind.Utc, from!.Value.Kind);
    }

    [Theory]
    // type / status
    [InlineData("foo", null, null, null, null, null)]
    [InlineData("1", null, null, null, null, null)]
    [InlineData("99", null, null, null, null, null)]
    [InlineData("Deposit,Withdrawal", null, null, null, null, null)]
    [InlineData(null, "foo", null, null, null, null)]
    [InlineData(null, "0", null, null, null, null)]
    // dates
    [InlineData(null, null, "not-a-date", null, null, null)]
    [InlineData(null, null, null, "2026-13-45", null, null)]
    [InlineData(null, null, "01/12/2026", null, null, null)]
    [InlineData(null, null, "2026-12-02", "2026-12-01", null, null)] // from after to
    [InlineData(null, null, "2026-12-01", "2026-12-01", null, null)] // empty range
    // paging
    [InlineData(null, null, null, null, 0, null)]
    [InlineData(null, null, null, null, -1, null)]
    [InlineData(null, null, null, null, 100001, null)]
    [InlineData(null, null, null, null, null, 0)]
    [InlineData(null, null, null, null, null, -5)]
    [InlineData(null, null, null, null, null, 101)]
    public async Task Invalid_input_is_rejected_before_touching_the_database(
        string? type, string? status, string? from, string? to, int? page, int? pageSize)
    {
        var setup = new Setup();

        await Assert.ThrowsAsync<InvalidRequestException>(
            () => setup.Service.GetHistoryAsync(Q(type, status, from, to, page, pageSize)));

        Assert.Equal(0, setup.Uow.TransactionRepository.HistoryCalls);
    }

    [Theory]
    [InlineData(1, 1)]
    [InlineData(1, 100)]
    [InlineData(100000, 100)]
    public async Task Boundary_page_values_are_accepted(int page, int pageSize)
    {
        var setup = new Setup();

        var result = await setup.Service.GetHistoryAsync(Q(page: page, pageSize: pageSize));

        Assert.Equal(page, result.Page);
        Assert.Equal(pageSize, result.PageSize);
    }

    [Fact]
    public async Task History_without_a_wallet_throws_not_found()
    {
        var setup = new Setup();
        setup.Uow.WalletRepository.Stored = null;

        await Assert.ThrowsAsync<WalletNotFoundException>(() => setup.Service.GetHistoryAsync(Q()));

        Assert.Equal(0, setup.Uow.TransactionRepository.HistoryCalls);
    }

    [Fact]
    public async Task Never_queries_a_wallet_that_belongs_to_someone_else()
    {
        var setup = new Setup();
        setup.WalletEntity.UserId = Guid.NewGuid();

        await Assert.ThrowsAsync<WalletNotFoundException>(() => setup.Service.GetHistoryAsync(Q()));

        Assert.Equal(0, setup.Uow.TransactionRepository.HistoryCalls);
    }

    // ---------------------------------------------------------------- details

    [Fact]
    public async Task Details_are_mapped_for_the_current_users_wallet()
    {
        var setup = new Setup();
        setup.Uow.TransactionRepository.RowToReturn =
            Row("TXN-ABC", LedgerEntryDirection.Debit, counterparty: "bob@example.com", balanceAfter: 60m);

        var dto = await setup.Service.GetDetailsAsync("  TXN-ABC  ");

        Assert.Equal((7, "TXN-ABC"), setup.Uow.TransactionRepository.LastDetailsCall!.Value); // wallet id + trimmed reference
        Assert.Equal("TXN-ABC", dto.ReferenceNumber);
        Assert.Equal("Debit", dto.Direction);
        Assert.Equal(60m, dto.BalanceAfter);
        Assert.Equal("b***@example.com", dto.Counterparty);
        Assert.Equal(DateTimeKind.Utc, dto.CreatedAt.Kind);
        Assert.Equal(DateTimeKind.Utc, dto.ProcessedAt!.Value.Kind);
    }

    [Fact]
    public async Task Details_of_a_transaction_the_wallet_did_not_take_part_in_throw_not_found()
    {
        var setup = new Setup(); // the repository finds nothing for this wallet

        await Assert.ThrowsAsync<TransactionNotFoundException>(() => setup.Service.GetDetailsAsync("TXN-OTHER"));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public async Task Blank_reference_is_not_found_without_querying(string? reference)
    {
        var setup = new Setup();

        await Assert.ThrowsAsync<TransactionNotFoundException>(() => setup.Service.GetDetailsAsync(reference));

        Assert.Null(setup.Uow.TransactionRepository.LastDetailsCall);
    }

    [Fact]
    public async Task Overlong_reference_is_not_found_without_querying()
    {
        var setup = new Setup();

        await Assert.ThrowsAsync<TransactionNotFoundException>(() => setup.Service.GetDetailsAsync(new string('x', 41)));

        Assert.Null(setup.Uow.TransactionRepository.LastDetailsCall);
    }

    [Fact]
    public async Task Details_without_a_wallet_throw_not_found()
    {
        var setup = new Setup();
        setup.Uow.WalletRepository.Stored = null;

        await Assert.ThrowsAsync<WalletNotFoundException>(() => setup.Service.GetDetailsAsync("TXN-1"));
    }
}