using Microsoft.EntityFrameworkCore;
using SDK.ERP.Domain.Entities.Accounting;
using SDK.ERP.Domain.Entities.Admin;
using SDK.ERP.Domain.Entities.Banking;
using SDK.ERP.Infrastructure.Data;

namespace SDK.ERP.Web.Helpers;

/// <summary>
/// Centralized helper for managing Company / Disbursing Bank Accounts and keeping
/// the Bank Accounts Master seamlessly synchronized with the Company Profile.
/// </summary>
public static class CompanyBankSyncHelper
{
    /// <summary>
    /// Resolves a valid ChartOfAccount Id for a BankAccount record so FK_BankAccounts_ChartOfAccounts_GlAccountId
    /// is always satisfied even on freshly initialized tenants.
    /// </summary>
    public static async Task<long> ResolveDefaultBankGlAccountIdAsync(ApplicationDbContext db, long companyId)
    {
        var existingBankGl = await db.ChartOfAccounts
            .IgnoreQueryFilters()
            .Where(a => a.CompanyId == companyId && a.IsActive)
            .OrderByDescending(a => a.AccountName.Contains("Bank"))
            .ThenBy(a => a.AccountCode)
            .Select(a => a.Id)
            .FirstOrDefaultAsync();

        if (existingBankGl > 0)
            return existingBankGl;

        var anyGl = await db.ChartOfAccounts
            .IgnoreQueryFilters()
            .OrderByDescending(a => a.AccountName.Contains("Bank"))
            .ThenBy(a => a.Id)
            .Select(a => a.Id)
            .FirstOrDefaultAsync();

        if (anyGl > 0)
            return anyGl;

        // No ChartOfAccounts exist at all — ensure an AccountGroup and create a default Bank GL ledger
        var group = await db.AccountGroups
            .OrderByDescending(g => g.GroupName.Contains("Bank") || g.GroupName.Contains("Current Asset"))
            .FirstOrDefaultAsync();

        if (group == null)
        {
            group = new AccountGroup
            {
                GroupCode = "CA",
                GroupName = "Current Assets",
                AccountCategory = "ASSET"
            };
            db.AccountGroups.Add(group);
            await db.SaveChangesAsync();
        }

        var bankGl = new ChartOfAccount
        {
            CompanyId = companyId > 0 ? companyId : 1,
            AccountCode = "1002",
            AccountName = "Corporate Bank Accounts",
            GroupId = group.Id,
            OpeningBalance = 0m,
            OpeningBalanceType = "DR",
            CurrentBalance = 0m,
            IsSystemAccount = true,
            IsActive = true
        };
        db.ChartOfAccounts.Add(bankGl);
        await db.SaveChangesAsync();
        return bankGl.Id;
    }

    /// <summary>
    /// Synchronizes the Company Profile's primary banking details (BankName, BankAccountNumber, BankIfsc, BankBranch)
    /// into the BankAccounts master table.
    /// When onlyIfNoBankAccountsExist is true, skips syncing if the company already has bank accounts in the master.
    /// </summary>
    public static async Task<BankAccount?> SyncFromCompanyProfileAsync(
        ApplicationDbContext db,
        Company? company,
        bool onlyIfNoBankAccountsExist = false)
    {
        if (company == null ||
            string.IsNullOrWhiteSpace(company.BankName) ||
            string.IsNullOrWhiteSpace(company.BankAccountNumber))
        {
            return null;
        }

        try
        {
            if (onlyIfNoBankAccountsExist)
            {
                var hasAny = await db.BankAccounts
                    .IgnoreQueryFilters()
                    .AnyAsync(b => b.CompanyId == company.Id);
                if (hasAny)
                    return null;
            }

            var acctNo = company.BankAccountNumber.Trim();
            var bankName = company.BankName.Trim();
            var ifsc = (company.BankIfsc ?? string.Empty).Trim().ToUpperInvariant();
            var branch = company.BankBranch?.Trim();

            var existing = await db.BankAccounts
                .IgnoreQueryFilters()
                .FirstOrDefaultAsync(b =>
                    b.CompanyId == company.Id &&
                    b.AccountNumber.ToLower() == acctNo.ToLower());

            if (existing != null)
            {
                existing.BankName = bankName;
                existing.BranchName = branch;
                if (!string.IsNullOrWhiteSpace(ifsc))
                    existing.IfscCode = ifsc;
                existing.IsActive = true;
                await db.SaveChangesAsync();
                return existing;
            }

            var glAccountId = await ResolveDefaultBankGlAccountIdAsync(db, company.Id);
            var created = new BankAccount
            {
                CompanyId = company.Id,
                GlAccountId = glAccountId,
                BankName = bankName,
                BranchName = branch,
                AccountNumber = acctNo,
                IfscCode = ifsc,
                AccountType = "CURRENT",
                BookBalance = 0m,
                IsActive = true
            };

            db.BankAccounts.Add(created);
            await db.SaveChangesAsync();
            return created;
        }
        catch
        {
            return null;
        }
    }

    /// <summary>
    /// Returns all active Disbursing / Company Bank Accounts for the company.
    /// If the BankAccounts master has no records for the company yet, automatically imports
    /// the primary bank account from the Company Profile so dropdowns are immediately populated.
    /// </summary>
    public static async Task<List<BankAccount>> GetActiveBankAccountsAsync(
        ApplicationDbContext db,
        long companyId)
    {
        try
        {
            var accounts = await db.BankAccounts
                .Where(b => b.IsActive && (companyId <= 0 || b.CompanyId == companyId))
                .OrderBy(b => b.BankName)
                .ThenBy(b => b.AccountNumber)
                .AsNoTracking()
                .ToListAsync();

            if (!accounts.Any() && companyId > 0)
            {
                var company = await db.Companies.AsNoTracking().FirstOrDefaultAsync(c => c.Id == companyId);
                if (company != null)
                {
                    await SyncFromCompanyProfileAsync(db, company, onlyIfNoBankAccountsExist: true);
                    accounts = await db.BankAccounts
                        .Where(b => b.IsActive && b.CompanyId == companyId)
                        .OrderBy(b => b.BankName)
                        .ThenBy(b => b.AccountNumber)
                        .AsNoTracking()
                        .ToListAsync();
                }
            }

            return accounts;
        }
        catch
        {
            return new List<BankAccount>();
        }
    }
}
