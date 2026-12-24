using FieldSalesDms.Web.Domain;
using FieldSalesDms.Web.Services;
using Microsoft.AspNetCore.Mvc;

namespace FieldSalesDms.Web.Pages.Admin.Distributors;

public class IndexModel(DistributorService distributors, DistributorLedgerService ledger, ScopeService scope, IClock clock, PermissionService perms) : CatalogPageModel(perms)
{
    [BindProperty(SupportsGet = true, Name = "loc")] public DistributorStatus? Filter { get; set; }
    public List<Distributor> All { get; private set; } = [];
    public IReadOnlyDictionary<int, DistributorLedger> Ledgers { get; private set; } = new Dictionary<int, DistributorLedger>();
    public DateOnly Today => clock.BusinessDate(clock.UtcNow);

    public bool CanTrace { get; private set; }

    public async Task OnGetAsync()
    {
        var s = await scope.CurrentAsync();
        CanTrace = s.Can(Perm.TraceView);
        All = await distributors.ListAsync(s);
        Ledgers = await ledger.AllAsync(s);
    }
}
