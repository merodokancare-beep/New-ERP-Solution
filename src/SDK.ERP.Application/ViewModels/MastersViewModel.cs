using SDK.ERP.Domain.Entities.Accounting;
using SDK.ERP.Domain.Entities.Admin;
using SDK.ERP.Domain.Entities.Banking;
using SDK.ERP.Domain.Entities.MasterData;

namespace SDK.ERP.Application.ViewModels;

public class MastersViewModel
{
    public List<Client> Clients { get; set; } = new();
    public List<Vendor> Vendors { get; set; } = new();
    public List<Item> Items { get; set; } = new();
    public List<TaxRate> TaxRates { get; set; } = new();
    public List<AccountGroup> AccountGroups { get; set; } = new();
    public List<ProjectType> ProjectTypes { get; set; } = new();
    public List<ExpenseType> ExpenseTypes { get; set; } = new();
    public List<StateMaster> States { get; set; } = new();
    public List<BankAccount> BankAccounts { get; set; } = new();
    public Company? CurrentCompany { get; set; }
}
