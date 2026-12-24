using System.Diagnostics;
using System.Text.RegularExpressions;
using FieldSalesDms.Web.Data;
using FieldSalesDms.Web.Domain;
using FieldSalesDms.Web.Services;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace FieldSalesDms.Tests.Perf;

/// <summary>
/// Dữ liệu giả lập một năm (2025-12-01..2026-11-30) để đo hiệu năng dashboard. Chỉ dùng trong test, không bao giờ chạy ở môi trường thật.
/// Tất định theo seed. Danh mục nhỏ (phân hiệu, xã, khu vực, sản phẩm, người dùng, nhà phân phối) đi qua EF; chứng từ lớn ghi bằng COPY nhị phân
/// (không qua EF, không ghi nhật ký sửa đổi): 5 phân hiệu, 30 khu vực, 30 chuyên viên, 150 xã, 3.000 điểm bán, 6 sản phẩm, ~111.000 phiếu đơn,
/// ~150.000 dòng hàng, ~139.000 điểm vị trí, ~3.100 phiếu nhận, ~9.300 chốt ngày, 52 kế hoạch tuần mỗi người; rồi chấm KPI 12 tháng và ANALYZE.
/// </summary>
public static class SyntheticData
{
    public const string BranchPrefix = "Phân hiệu giả lập ";
    public const string AdminPhone = "0900000001";
    public const string Password = AppFixture.Password;
    public static readonly DateOnly From = new(2025, 12, 1), To = new(2026, 11, 30);

    public sealed record Summary(int Visits, int Lines, int Pings, int Receipts, int DayCloses, int Outlets, TimeSpan Load, TimeSpan Kpi);

    public static async Task<bool> ExistsAsync(IServiceProvider services)
    {
        using var scope = services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<AppDbContext>().Branches.AnyAsync(b => b.Name.StartsWith(BranchPrefix));
    }

    public static async Task<Summary> SeedAsync(IServiceProvider services, string connectionString, int seed = 42)
    {
        var sw = Stopwatch.StartNew();
        var rnd = new Random(seed);
        using var scope = services.CreateScope();
        var sp = scope.ServiceProvider;
        var db = sp.GetRequiredService<AppDbContext>();
        var users = sp.GetRequiredService<UserManager<AppUser>>();

        // --- Danh mục nhỏ qua EF ---
        var admin = new AppUser { UserName = AdminPhone, PhoneNumber = AdminPhone, FullName = "Trưởng phòng Giả lập", MustChangePassword = false, Status = AccountStatus.Active };
        Check(await users.CreateAsync(admin, Password));
        Check(await users.AddToRoleAsync(admin, AppRoles.Admin));

        var products = Enumerable.Range(1, 6).Select(i => new Product
        {
            Code = $"GL{i}", Name = $"Sản phẩm giả lập {i}", ShortName = $"SP{i}", Price = 12_000 + 3_000 * i, SortOrder = 100 + i, Status = ProductStatus.Regular,
        }).ToList();
        db.Products.AddRange(products);
        var provinces = Enumerable.Range(1, 5).Select(i => new Province { Code = $"GL{i:D2}", Name = $"Tỉnh giả lập {i}" }).ToList();
        db.Provinces.AddRange(provinces);
        await db.SaveChangesAsync();

        var branches = provinces.Select((p, i) => new Branch { Name = BranchPrefix + (i + 1), ProvinceId = p.Id }).ToList();
        db.Branches.AddRange(branches);
        await db.SaveChangesAsync();

        var reps = new List<(AppUser User, int Branch, int AreaIndex, double Lat, double Lng)>();
        var areas = new List<SalesArea>();
        var communesOf = new Dictionary<int, List<int>>(); // khu vực (thứ tự) → xã
        for (var b = 0; b < 5; b++)
        {
            double bLat = 20.6 + 0.35 * b, bLng = 105.3 + 0.3 * b;
            for (var a = 0; a < 6; a++)
            {
                var idx = b * 6 + a;
                var communes = Enumerable.Range(1, 5).Select(c => new Commune
                {
                    Code = $"GL{idx:D2}{c}", Name = $"Xã giả lập {idx + 1}.{c}", SearchText = $"xa gia lap {idx + 1}.{c}", ProvinceId = provinces[b].Id,
                }).ToList();
                db.Communes.AddRange(communes);
                await db.SaveChangesAsync();
                communesOf[idx] = communes.Select(c => c.Id).ToList();

                var rep = new AppUser
                {
                    UserName = $"09100{idx:D5}", PhoneNumber = $"09100{idx:D5}", FullName = $"Chuyên viên giả lập {idx + 1:D2}", MustChangePassword = false, Status = AccountStatus.Active,
                    BranchId = branches[b].Id, StartDate = new DateOnly(2024, 1, 2), LocationNoticeAckVersion = "1",
                };
                Check(await users.CreateAsync(rep, Password));
                Check(await users.AddToRoleAsync(rep, AppRoles.Rep));
                var area = new SalesArea { Name = $"Khu vực giả lập {idx + 1}", BranchId = branches[b].Id, SortOrder = a };
                foreach (var c in communes) area.Communes.Add(new SalesAreaCommune { CommuneId = c.Id });
                area.Assignments.Add(new SalesAreaAssignment { RepId = rep.Id, Role = AreaRole.Primary, FromDate = new DateOnly(2024, 1, 2) });
                areas.Add(area);
                reps.Add((rep, branches[b].Id, idx, bLat + 0.08 * (a / 3) , bLng + 0.08 * (a % 3)));
            }
        }
        db.SalesAreas.AddRange(areas);
        var distributors = branches.Select((br, i) =>
        {
            var d = new Distributor
            {
                Name = $"Nhà phân phối giả lập {i + 1}", BranchId = br.Id, ProvinceId = br.ProvinceId, Phone = $"09200000{i:D2}", LicenseNo = "GP-GL", LicenseExpiresOn = new(2030, 1, 1),
                Status = DistributorStatus.Active, ActivatedAtUtc = new DateTime(2024, 1, 1, 0, 0, 0, DateTimeKind.Utc),
            };
            d.Warehouses.Add(new DistributorWarehouse { Name = "Kho chính" });
            return d;
        }).ToList();
        db.Distributors.AddRange(distributors);
        await db.SaveChangesAsync();
        var reason = await db.NoSaleReasons.OrderBy(r => r.SortOrder).Select(r => r.Id).FirstAsync();

        // --- Chứng từ lớn bằng COPY ---
        var now = DateTime.UtcNow;
        var photos = reps.Select(r => new Photo
        {
            Id = Guid.NewGuid(), RepId = r.User.Id, Kind = PhotoKind.ReceiptDocument, RelativePath = "photos/gia-lap.jpg", ContentType = "image/jpeg", BusinessDate = From, UploadedAtUtc = now,
        }).ToList();

        var outletId = await NextIdAsync(db, "Outlets");
        var outlets = new List<Outlet>();
        var outletsOf = new Dictionary<Guid, List<Outlet>>();
        foreach (var r in reps)
        {
            var mine = new List<Outlet>();
            for (var i = 0; i < 100; i++)
            {
                var o = new Outlet
                {
                    Id = outletId++, Code = $"GL{r.AreaIndex:D2}{i:D3}", Name = $"Tạp hóa giả lập {r.AreaIndex + 1}.{i + 1}", CommuneId = communesOf[r.AreaIndex][i % 5],
                    Latitude = r.Lat + (rnd.NextDouble() - .5) * .06, Longitude = r.Lng + (rnd.NextDouble() - .5) * .06, AssignedRepId = r.User.Id, IsVerified = true,
                    LifecycleStage = LifecycleStage.Active, Tier = OutletTier.Silver, SearchText = $"tap hoa gia lap {r.AreaIndex + 1}.{i + 1}", CreatedAtUtc = now, UpdatedAtUtc = now,
                };
                mine.Add(o);
            }
            outlets.AddRange(mine);
            outletsOf[r.User.Id] = mine;
        }

        var visits = new List<Visit>(115_000);
        var lines = new List<VisitLine>(160_000);
        var pings = new List<LocationPing>(145_000);
        var closes = new List<DayClose>(9_500);
        var receipts = new List<StockReceipt>(3_200);
        var receiptLines = new List<StockReceiptLine>(6_400);
        var plans = new List<WeeklyPlan>();
        var planDays = new List<PlanDay>();
        var planCommunes = new List<PlanDayCommune>();
        int visitId = await NextIdAsync(db, "Visits"), lineId = await NextIdAsync(db, "VisitLines"), receiptId = await NextIdAsync(db, "StockReceipts"),
            receiptLineId = await NextIdAsync(db, "StockReceiptLines"), closeId = await NextIdAsync(db, "DayCloses"), planId = await NextIdAsync(db, "WeeklyPlans"),
            planDayId = await NextIdAsync(db, "PlanDays"), planCommuneId = await NextIdAsync(db, "PlanDayCommunes");
        long pingId = await NextIdAsync(db, "LocationPings");
        DateTime Vn(DateOnly d, double hours) => d.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc).AddHours(hours - 7);

        foreach (var (r, ri) in reps.Select((r, i) => (r, i)))
        {
            var mine = outletsOf[r.User.Id];
            var dist = distributors[ri / 6];
            for (var d = From; d <= To; d = d.AddDays(1))
            {
                if (d.DayOfWeek == DayOfWeek.Sunday) continue;
                if (d.DayOfWeek == DayOfWeek.Monday)
                {
                    var plan = new WeeklyPlan { Id = planId++, RepId = r.User.Id, WeekStart = d, Status = PlanStatus.Submitted, SubmittedAtUtc = Vn(d.AddDays(-1), 10), CreatedAtUtc = now, UpdatedAtUtc = now };
                    plans.Add(plan);
                    for (var k = 0; k < 6; k++)
                    {
                        var day = new PlanDay { Id = planDayId++, WeeklyPlanId = plan.Id, Date = d.AddDays(k), DayType = PlanDayType.Field };
                        planDays.Add(day);
                        planCommunes.Add(new PlanDayCommune { Id = planCommuneId++, PlanDayId = day.Id, CommuneId = communesOf[r.AreaIndex][k % 5] });
                    }
                }
                foreach (var h in new[] { 7.3, 12.0, 16.0 })
                    pings.Add(new LocationPing { Id = pingId++, RepId = r.User.Id, AtUtc = Vn(d, h), BusinessDate = d, Latitude = r.Lat, Longitude = r.Lng, Source = LocationSource.AppOpen });
                if (d.DayOfWeek is DayOfWeek.Monday or DayOfWeek.Thursday)
                {
                    var at = Vn(d, 7);
                    var rc = new StockReceipt
                    {
                        Id = receiptId++, ClientId = Guid.NewGuid(), RepId = r.User.Id, DistributorId = dist.Id, DistributorWarehouseId = dist.Warehouses[0].Id, ReceivedAtUtc = at, BusinessDate = d,
                        DocumentPhotoId = photos[ri].Id, CheckStatus = ReceiptCheckStatus.Checked, CreatedAtUtc = at, UpdatedAtUtc = at,
                    };
                    receipts.Add(rc);
                    foreach (var p in products.OrderBy(_ => rnd.Next()).Take(2))
                        receiptLines.Add(new StockReceiptLine { Id = receiptLineId++, StockReceiptId = rc.Id, ProductId = p.Id, Quantity = 200 + rnd.Next(200) });
                    pings.Add(new LocationPing { Id = pingId++, RepId = r.User.Id, AtUtc = at, BusinessDate = d, Latitude = r.Lat + .01, Longitude = r.Lng + .01, Source = LocationSource.Receipt, RefId = rc.Id });
                }
                var t = 7.5;
                for (var k = 0; k < 12; k++)
                {
                    t += 0.6 + rnd.NextDouble() * 0.3;
                    var o = mine[rnd.Next(mine.Count)];
                    var at = Vn(d, t);
                    var sold = rnd.NextDouble() < .65;
                    var meters = rnd.NextDouble() < .05 ? 250 + rnd.Next(500) : 5 + rnd.Next(150);
                    var v = new Visit
                    {
                        Id = visitId++, ClientId = Guid.NewGuid(), RepId = r.User.Id, OutletId = o.Id, StartedAtUtc = at.AddMinutes(-6), VisitedAtUtc = at, ReceivedAtUtc = at.AddSeconds(5),
                        BusinessDate = d, Result = sold ? VisitResult.Sold : VisitResult.NotSold, NoSaleReasonId = sold ? null : reason, EntryMode = EntryMode.OnSite,
                        Latitude = o.Latitude + .0002, Longitude = o.Longitude, AccuracyMeters = 12, DistanceMeters = meters, Flags = meters > 200 ? VisitFlags.FarFromOutlet : VisitFlags.None,
                        Status = VisitStatus.Saved, CreatedAtUtc = at, UpdatedAtUtc = at,
                    };
                    if (sold)
                    {
                        foreach (var p in products.OrderBy(_ => rnd.Next()).Take(1 + rnd.Next(3)))
                        {
                            var q = 10 + rnd.Next(50);
                            lines.Add(new VisitLine { Id = lineId++, VisitId = v.Id, ProductId = p.Id, Quantity = q, UnitPrice = p.Price, Amount = p.Price * q });
                            v.TotalAmount += p.Price * q;
                        }
                    }
                    visits.Add(v);
                    pings.Add(new LocationPing { Id = pingId++, RepId = r.User.Id, AtUtc = at, BusinessDate = d, Latitude = v.Latitude!.Value, Longitude = v.Longitude!.Value, Source = LocationSource.Visit, RefId = v.Id });
                }
                closes.Add(new DayClose { Id = closeId++, RepId = r.User.Id, BusinessDate = d, ClosedAtUtc = Vn(d, 18) });
            }
        }

        await using (var conn = new NpgsqlConnection(connectionString))
        {
            await conn.OpenAsync();
            var model = db.Model;
            await CopyAsync(conn, model, photos);
            await CopyAsync(conn, model, outlets);
            await CopyAsync(conn, model, visits);
            await CopyAsync(conn, model, lines);
            await CopyAsync(conn, model, pings);
            await CopyAsync(conn, model, receipts);
            await CopyAsync(conn, model, receiptLines);
            await CopyAsync(conn, model, closes);
            await CopyAsync(conn, model, plans);
            await CopyAsync(conn, model, planDays);
            await CopyAsync(conn, model, planCommunes);
            foreach (var table in new[] { "Outlets", "Visits", "VisitLines", "LocationPings", "StockReceipts", "StockReceiptLines", "DayCloses", "WeeklyPlans", "PlanDays", "PlanDayCommunes" })
            {
                await using var cmd = new NpgsqlCommand($"SELECT setval(pg_get_serial_sequence('\"{table}\"', 'Id'), (SELECT MAX(\"Id\") FROM \"{table}\"))", conn);
                await cmd.ExecuteNonQueryAsync();
            }
        }
        var load = sw.Elapsed;

        // --- KPI 12 tháng (số tạm tính như job đêm) ---
        sw.Restart();
        using (var kpiScope = services.CreateScope())
        {
            var kpi = kpiScope.ServiceProvider.GetRequiredService<KpiService>();
            for (var m = From; m <= To; m = m.AddMonths(1))
                await kpi.ComputeMonthForAllAsync(m.Year, m.Month, m.AddMonths(1).AddDays(-1));
        }
        var kpiTime = sw.Elapsed;
        await using (var conn = new NpgsqlConnection(connectionString))
        {
            await conn.OpenAsync();
            await using var cmd = new NpgsqlCommand("ANALYZE", conn) { CommandTimeout = 600 };
            await cmd.ExecuteNonQueryAsync();
        }
        return new(visits.Count, lines.Count, pings.Count, receipts.Count, closes.Count, outlets.Count, load, kpiTime);
    }

    private static void Check(IdentityResult r)
    {
        if (!r.Succeeded) throw new InvalidOperationException(string.Join("; ", r.Errors.Select(e => e.Description)));
    }

    private static async Task<int> NextIdAsync(AppDbContext db, string table)
    {
        var conn = db.Database.GetDbConnection();
        if (conn.State != System.Data.ConnectionState.Open) await conn.OpenAsync();
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = $"SELECT COALESCE(MAX(\"Id\"), 0) + 1 FROM \"{table}\"";
        return Convert.ToInt32(await cmd.ExecuteScalarAsync());
    }

    /// <summary>Ghi danh sách entity bằng COPY nhị phân, cột và kiểu lấy từ mô hình EF (kể cả bộ chuyển enum sang chữ, jsonb).</summary>
    private static async Task CopyAsync<T>(NpgsqlConnection conn, IModel model, IReadOnlyList<T> rows) where T : class
    {
        if (rows.Count == 0) return;
        var et = model.FindEntityType(typeof(T))!;
        var table = StoreObjectIdentifier.Table(et.GetTableName()!, et.GetSchema());
        var props = et.GetProperties().Where(p => p.PropertyInfo is not null && p.GetColumnName(table) is { } c && c != "xmin").ToList();
        var cols = string.Join(", ", props.Select(p => $"\"{p.GetColumnName(table)}\""));
        var types = props.Select(p => Regex.Replace(p.GetColumnType(), @"\(.*?\)", "")).ToArray();
        var converters = props.Select(p => p.GetTypeMapping().Converter).ToArray();
        await using var w = await conn.BeginBinaryImportAsync($"COPY \"{table.Name}\" ({cols}) FROM STDIN (FORMAT BINARY)");
        foreach (var row in rows)
        {
            await w.StartRowAsync();
            for (var i = 0; i < props.Count; i++)
            {
                var v = props[i].PropertyInfo!.GetValue(row);
                if (v is not null && converters[i] is { } conv) v = conv.ConvertToProvider(v);
                if (v is null) await w.WriteNullAsync();
                else await w.WriteAsync(v, types[i]);
            }
        }
        await w.CompleteAsync();
    }
}
