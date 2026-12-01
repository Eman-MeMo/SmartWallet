using Microsoft.EntityFrameworkCore;
using SmartWallet.Application.Abstractions.Repositories;
using SmartWallet.Application.DTOs.TransactionHistory;
using SmartWallet.Domain.Entities;
using SmartWallet.Domain.Enums;
using SmartWallet.Infrastructure.Data;
using System;
using System.Collections.Generic;
using System.Text;

namespace SmartWallet.Infrastructure.Repositories
{
    public class TransactionRepository(SmartWalletContext context)
    : GenericRepository<Transaction>(context), ITransactionRepository
    {
        public async Task<Transaction?> GetByIdempotencyKeyAsync(
            Guid userId, string idempotencyKey, CancellationToken cancellationToken = default)
            => await _dbSet.AsNoTracking().SingleOrDefaultAsync(
                t => t.InitiatedByUserId == userId && t.IdempotencyKey == idempotencyKey, cancellationToken);


        public async Task<TransactionHistoryPage> GetHistoryAsync(
            int walletId, TransactionFilter filter, int page, int pageSize, CancellationToken cancellationToken = default)
        {
            var query = _dbSet.AsNoTracking()
                .Where(t => t.SourceWalletId == walletId || t.DestinationWalletId == walletId);

            if (filter.Type is { } type) query = query.Where(t => t.Type == type);
            if (filter.Status is { } status) query = query.Where(t => t.Status == status);
            if (filter.FromUtc is { } from) query = query.Where(t => t.CreatedAt >= from);
            if (filter.ToUtc is { } to) query = query.Where(t => t.CreatedAt < to);

            var total = await query.CountAsync(cancellationToken);

            var ordered = query.OrderByDescending(t => t.CreatedAt).ThenByDescending(t => t.Id)
                .Skip((page - 1) * pageSize)
                .Take(pageSize);

            var rows = await ProjectToRows(ordered, walletId).ToListAsync(cancellationToken);
            return new TransactionHistoryPage(rows, total);
        }

        public async Task<TransactionHistoryRow?> GetForWalletAsync(
            int walletId, string referenceNumber, CancellationToken cancellationToken = default)
        {
            var query = _dbSet.AsNoTracking().Where(t =>
                t.ReferenceNumber == referenceNumber &&
                (t.SourceWalletId == walletId || t.DestinationWalletId == walletId));

            return await ProjectToRows(query, walletId).FirstOrDefaultAsync(cancellationToken);
        }

        private IQueryable<TransactionHistoryRow> ProjectToRows(IQueryable<Transaction> query, int walletId)
            => query.Select(t => new TransactionHistoryRow(
                t.ReferenceNumber,
                t.Type,
                t.Status,
                t.Amount,
                t.Currency.Code,
                t.Description,
                t.CreatedAt,
                t.ProcessedAt,
                t.SourceWalletId == walletId ? LedgerEntryDirection.Debit : LedgerEntryDirection.Credit,
                _context.LedgerEntry
                    .Where(e => e.TransactionId == t.Id && e.WalletId == walletId)
                    .Select(e => (decimal?)e.BalanceAfter)
                    .FirstOrDefault(),
                t.SourceWalletId == walletId
                    ? (t.DestinationWallet != null ? t.DestinationWallet.User.Email : null)
                    : (t.SourceWallet != null ? t.SourceWallet.User.Email : null)));
    }
}
