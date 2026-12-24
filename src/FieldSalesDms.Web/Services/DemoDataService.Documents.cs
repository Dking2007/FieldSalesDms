using FieldSalesDms.Web.Domain;
using Microsoft.EntityFrameworkCore;

namespace FieldSalesDms.Web.Services;

public partial class DemoDataService
{
    private const int PlanWeeks = 13, VisitsPerDay = 5, RestockEvery = 6;

    /// <summary>Index: thứ tự điểm bán trong bộ mẫu (chọn ảnh, mức lấy hàng). StoppedOn: ngày ngừng mua.</summary>
    private sealed record DemoOutlet(int Id, int CommuneId, double Lat, double Lng, int Index, DateOnly? StoppedOn);

    /// <summary>
    /// Chứng từ HistoryDays ngày (hơn 52 tuần để có so cùng kỳ, BR-183): phiếu nhận, phiếu đơn có ảnh và vị trí, chốt ngày có chữ ký, kế hoạch tuần, kiểm kê cuối tháng
    /// của chuyên viên (không bán quá hàng trên tay); tồn đầu, phiếu công ty xuất và báo cáo bán ra hằng tháng của nhà phân phối. Sản lượng đi dần từ mức năm trước
    /// tới mức hiện tại theo growth của địa bàn. Cố ý để sót vài chỗ (chưa chốt ngày, thiếu ảnh, xa điểm bán, chưa trình kế hoạch) để màn hồ sơ có việc.
    /// </summary>
    private async Task<int> AddDocumentsAsync(double[] growths, Distributor[] distributors, Product[] products, List<AppUser> reps, Dictionary<Guid, List<DemoOutlet>> outlets,
        DateOnly launch, DateOnly start, DateOnly today, DateTime now)
    {
        var random = new Random(2);
        // Người ghi số công ty xuất, kiểm tra phiếu: tài khoản văn phòng đầu tiên nếu có, không thì chuyên viên đầu tiên
        var adminId = await db.Users.Where(u => db.UserRoles.Any(ur => ur.UserId == u.Id && db.Roles.Any(r => r.Id == ur.RoleId && (r.Name == AppRoles.Admin || r.Name == AppRoles.Supervisor))))
            .Select(u => (Guid?)u.Id).FirstOrDefaultAsync() ?? reps[0].Id;
        var reasons = await db.NoSaleReasons.OrderBy(r => r.SortOrder).Select(r => r.Id).ToListAsync();
        var distributorIds = distributors.Select(d => d.Id).ToList();
        var warehouses = await db.DistributorWarehouses.Where(w => distributorIds.Contains(w.DistributorId)).ToDictionaryAsync(w => w.DistributorId, w => w.Id);
        var prodB = products[1].Id;
        DateTime At(DateOnly d, int hour, int minute = 0) => clock.StartOfDayUtc(d).AddHours(hour).AddMinutes(minute);
        // Khả năng một lượt ghé có lấy sản phẩm đó; tổng không đổi trước và sau ngày ra mắt Sản phẩm B để so cùng kỳ không bị lệch
        double Chance(int product, DateOnly day) => (Array.FindIndex(products, p => p.Id == product), day >= launch) switch
        {
            (0, true) => .33, (0, _) => .38, (1, true) => .15, (1, _) => 0, (2, true) => .28, (2, _) => .33, (_, true) => .24, _ => .29,
        };
        var firstPlan = WeekMath.WeekStartOf(today).AddDays(-7 * (PlanWeeks - 1));
        var count = 0;
        var receipts = new List<StockReceipt>();
        var received = new Dictionary<(int Distributor, int Product, int Month), int>();

        for (var i = 0; i < reps.Count; i++)
        {
            var (rep, distributor, growth) = (reps[i].Id, distributorIds[i / 2], growths[i / 2]);
            var mine = outlets[rep];
            var held = products.ToDictionary(p => p.Id, _ => 0);
            var round = new Queue<DemoOutlet[]>();
            WeeklyPlan? plan = null;
            for (var day = start; day <= today; day = day.AddDays(1))
            {
                // Mức bán đi thẳng từ 1/growth (đầu kỳ) tới 1 (hôm nay): cùng kỳ năm trước ≈ 1/growth của hiện tại
                var dayNo = day.DayNumber - start.DayNumber;
                var level = 1 / growth + (1 - 1 / growth) * dayNo / (double)(today.DayNumber - start.DayNumber);

                // Nhận hàng: bù cho đủ khoảng 12 ngày bán. Chuyên viên thứ 11 bỏ các lần gần đây nên sắp hết hàng
                if ((dayNo == 0 || day == launch || dayNo % RestockEvery == i % RestockEvery) && !(i == 10 && day > today.AddDays(-9))) AddReceipt(day, level);
                if (day.DayOfWeek != DayOfWeek.Sunday) AddWorkingDay(day, level);
                // Kiểm kê cuối tháng; chuyên viên thứ 6 chưa nộp bản tháng trước
                if (day.AddDays(1).Day == 1 && day < today && !(i == 5 && day > today.AddDays(-31)))
                {
                    var sheet = new StockCount { RepId = rep, Year = day.Year, Month = day.Month, SubmittedAtUtc = At(day, 18), BookAsOfUtc = At(day, 18), SignaturePhotoId = Sign(day, At(day, 18)) };
                    foreach (var p in products.Where(p => p.Id != prodB || day >= launch))
                        sheet.Lines.Add(new StockCountLine { ProductId = p.Id, BookQuantity = held[p.Id], CountedQuantity = Math.Max(0, held[p.Id] - (random.Next(8) == 0 ? 2 : 0)) });
                    db.StockCounts.Add(sheet);
                    count++;
                }
            }
            // Lưu từng chuyên viên rồi bỏ theo dõi, tránh giữ vài chục nghìn đối tượng trong bộ nhớ
            await db.SaveChangesAsync();
            db.ChangeTracker.Clear();

            Guid Sign(DateOnly day, DateTime at)
            {
                var photo = NewPhoto(rep, PhotoKind.Signature, "chu-ky.svg", day, at);
                db.Photos.Add(photo);
                return photo.Id;
            }

            void AddReceipt(DateOnly day, double level)
            {
                var lines = products.Select(p => (Product: p, Qty: ((int)(VisitsPerDay * level * Chance(p.Id, day) * 12.5 * 12) - held[p.Id] + 9) / 10 * 10)).Where(x => x.Qty > 0).ToList();
                var receivedAt = At(day, 7, 30);
                if (lines.Count == 0 || receivedAt > now) return;
                var (no, file) = ($"PX-{day:ddMM}-{i + 1:D2}", "phieu-cu.svg");
                if (day > today.AddDays(-35))
                    WritePicture(file = $"phieu-{day:yyyyMMdd}-{i}.svg", DemoPictures.Receipt(distributors[i / 2].Name, no, day, reps[i].FullName, lines.Select(x => (x.Product.Name, x.Qty))));
                var photo = NewPhoto(rep, PhotoKind.ReceiptDocument, file, day, receivedAt);
                db.Photos.Add(photo);
                var receipt = new StockReceipt
                {
                    ClientId = Guid.NewGuid(), RepId = rep, DistributorId = distributor, DistributorWarehouseId = warehouses[distributor], ReceivedAtUtc = receivedAt,
                    BusinessDate = day, DocumentPhotoId = photo.Id, DocumentNo = no, CheckStatus = ReceiptCheckStatus.Pending,
                };
                if (day <= today.AddDays(-4)) (receipt.CheckStatus, receipt.CheckedById, receipt.CheckedAtUtc) = (ReceiptCheckStatus.Checked, adminId, At(day.AddDays(1), 9));
                if (i == 3 && day <= today.AddDays(-4) && day > today.AddDays(-10)) (receipt.CheckStatus, receipt.CheckNote) = (ReceiptCheckStatus.NeedsSupplement, "Ảnh mờ, chưa đọc được số bao Sản phẩm A. Chụp lại phiếu này.");
                foreach (var (p, qty) in lines)
                {
                    receipt.Lines.Add(new StockReceiptLine { ProductId = p.Id, Quantity = qty });
                    held[p.Id] += qty;
                    var key = (distributor, p.Id, day.Year * 12 + day.Month);
                    received[key] = received.GetValueOrDefault(key) + qty;
                }
                receipts.Add(receipt);
                count++;
            }

            void AddWorkingDay(DateOnly day, double level)
            {
                var open = mine.Where(o => o.StoppedOn is null || day < o.StoppedOn).ToList();
                if (round.Count == 0) foreach (var chunk in open.OrderBy(_ => random.Next()).Chunk(VisitsPerDay)) round.Enqueue(chunk);
                var route = round.Dequeue();
                // Chuyên viên thứ 12 chưa trình kế hoạch tuần này
                if (day.DayOfWeek == DayOfWeek.Monday && day >= firstPlan && !(i == 11 && day > today.AddDays(-7)))
                {
                    plan = new WeeklyPlan { RepId = rep, WeekStart = day, Status = PlanStatus.Submitted, SubmittedAtUtc = At(day.AddDays(-1), random.Next(10, 21)) };
                    db.WeeklyPlans.Add(plan);
                    count++;
                }
                if (plan is not null && plan.WeekStart == WeekMath.WeekStartOf(day)) AddPlanDay(plan, day, route);

                var visits = (int)Math.Round(VisitsPerDay * level + random.NextDouble() - 0.5); // dao động nhỏ để % so cùng kỳ bám growth của địa bàn
                var gap = 540 / Math.Max(1, visits); // rải từ 8 giờ tới 17 giờ
                for (var v = 0; v < visits; v++)
                {
                    var at = At(day, 8, v * gap + random.Next(0, gap - 10));
                    if (day == today && at > now) break;
                    AddVisit(v < route.Length ? route[v] : open[random.Next(open.Count)], at, day);
                    count++;
                }
                // Hôm nay chưa chốt; lịch các ngày còn lại của tuần này thì trình trước
                if (day == today)
                {
                    for (var next = day.AddDays(1); plan is not null && next < plan.WeekStart.AddDays(6); next = next.AddDays(1))
                        AddPlanDay(plan, next, [.. open.OrderBy(_ => random.Next()).Take(VisitsPerDay)]);
                    // Cuối tuần thì lịch tuần sau đã trình gần đủ, mỗi người một ngày nhận hàng
                    var coming = WeekMath.DefaultPlanningWeek(today);
                    if (coming > today && i is not (9 or 11))
                    {
                        var ahead = new WeeklyPlan { RepId = rep, WeekStart = coming, Status = PlanStatus.Submitted, SubmittedAtUtc = At(today.AddDays(-1), 17 + i % 4, i * 4) };
                        foreach (var next in WeekMath.WorkDays(coming))
                            if (next.DayNumber % 6 == i % 6) ahead.Days.Add(new PlanDay { Date = next, DayType = PlanDayType.Restock });
                            else AddPlanDay(ahead, next, [.. open.GroupBy(o => o.CommuneId).OrderBy(_ => random.Next()).First().OrderBy(_ => random.Next()).Take(VisitsPerDay + random.Next(4))]);
                        db.WeeklyPlans.Add(ahead);
                        count++;
                    }
                    return;
                }
                if (day > today.AddDays(-20) && random.Next(25) == 0) return;
                db.DayCloses.Add(new DayClose { RepId = rep, BusinessDate = day, ClosedAtUtc = At(day, 17, 30), SignaturePhotoId = Sign(day, At(day, 17, 30)) });
                count++;
            }

            static void AddPlanDay(WeeklyPlan week, DateOnly day, DemoOutlet[] route)
            {
                var planDay = new PlanDay { Date = day, DayType = PlanDayType.Field };
                foreach (var c in route.Select(o => o.CommuneId).Distinct()) planDay.Communes.Add(new PlanDayCommune { CommuneId = c });
                for (var n = 0; n < route.Length; n++) planDay.Outlets.Add(new PlanDayOutlet { OutletId = route[n].Id, Sequence = n + 1 });
                week.Days.Add(planDay);
            }

            void AddVisit(DemoOutlet o, DateTime at, DateOnly day)
            {
                var recent = day > today.AddDays(-25);
                var far = recent && random.Next(45) == 0;
                var (lat, lng) = (o.Lat + (far ? 0.0038 : (random.NextDouble() - 0.5) * 0.0004), o.Lng + (random.NextDouble() - 0.5) * 0.0004);
                var visit = new Visit
                {
                    ClientId = Guid.NewGuid(), RepId = rep, OutletId = o.Id, StartedAtUtc = at.AddMinutes(-6), VisitedAtUtc = at, ReceivedAtUtc = at.AddMinutes(1), BusinessDate = day, EntryMode = EntryMode.OnSite,
                    Status = VisitStatus.Saved, Result = VisitResult.NotSold, Latitude = lat, Longitude = lng, AccuracyMeters = random.Next(6, 25), DistanceMeters = (int)Geo.DistanceMeters(lat, lng, o.Lat, o.Lng),
                    Flags = far ? VisitFlags.FarFromOutlet : VisitFlags.None, Explanation = far && random.Next(3) > 0 ? "Chủ quán hẹn giao ở chợ." : null,
                };
                if (!(recent && random.Next(60) == 0))
                {
                    var photo = NewPhoto(rep, PhotoKind.VisitCheckIn, ShopFile(o.Index), day, at.AddMinutes(-2), lat, lng);
                    db.Photos.Add(photo);
                    visit.PhotoId = photo.Id;
                }
                // Cứ 5 điểm có 1 đại lý lấy nhiều, bình quân vẫn giữ nguyên
                var weight = o.Index % OutletsPerSite % 5 == 0 ? 2.2 : 0.7;
                foreach (var p in products.Where(p => random.NextDouble() < Chance(p.Id, day) * (p.Id != prodB ? 1 : o.Index % OutletsPerSite % 5 == 2 ? 1.8 : 0.8)))
                {
                    var qty = Math.Min(held[p.Id], Math.Max(1, (int)Math.Round(random.Next(1, 5) * 5 * weight)));
                    if (qty <= 0) continue;
                    held[p.Id] -= qty;
                    visit.Lines.Add(new VisitLine { ProductId = p.Id, Quantity = qty, UnitPrice = p.Price, Amount = p.Price * qty });
                }
                if (visit.Lines.Count > 0) (visit.Result, visit.TotalAmount) = (VisitResult.Sold, visit.Lines.Sum(l => l.Amount));
                else visit.NoSaleReasonId = reasons[random.Next(reasons.Count)];
                if (day >= launch && visit.Lines.All(l => l.ProductId != prodB) && random.Next(6) == 0)
                    visit.Feedback.Add(new VisitFeedback { ProductId = prodB, Feedback = (ProductFeedback)random.Next(4) });
                db.Visits.Add(visit);
            }
        }
        // Lưu theo thứ tự ngày để bảng tin phiếu nhận (xếp theo mã) có đủ các chuyên viên
        db.StockReceipts.AddRange(receipts.OrderBy(r => r.ReceivedAtUtc));
        await db.SaveChangesAsync();

        // Nhà phân phối: tồn đầu trước tháng đầu, mỗi tháng công ty xuất hơn lượng chuyên viên nhận, báo cáo bán ra mỗi tháng đủ
        var firstMonth = new DateOnly(start.Year, start.Month, 1);
        for (var n = 0; n < distributorIds.Count; n++)
        {
            var (d, other) = (distributorIds[n], 1.05 + 0.03 * n); // bán thêm cho kênh khác, mỗi nơi một mức
            var spare = n == 3 ? 40 : 400; // một nơi luôn nhập sát nút nên sắp hết hàng
            var left = products.ToDictionary(p => p.Id, p => p.Id == prodB ? 0 : spare);
            foreach (var p in products) db.DistributorOpeningStocks.Add(new DistributorOpeningStock { DistributorId = d, ProductId = p.Id, AsOf = firstMonth.AddDays(-1), Quantity = left[p.Id] });
            for (var m = firstMonth; m <= today; m = m.AddMonths(1))
            {
                var key = m.Year * 12 + m.Month;
                var moved = products.Select(p => (p.Id, Qty: received.GetValueOrDefault((d, p.Id, key)))).Where(x => x.Qty > 0).ToList();
                if (moved.Count == 0) continue;
                var shipment = new DistributorShipment { DistributorId = d, ShippedOn = m < start ? start : m, CompanyDocNo = $"PX-DEMO-{d}-{m:MMyy}", CreatedById = adminId };
                foreach (var (p, qty) in moved)
                {
                    // Công ty xuất vừa đủ bán trong tháng và gối đầu thêm một ít
                    var sold = (int)(qty * other);
                    var ship = Math.Max(0, (sold + spare - left[p] + 99) / 100 * 100);
                    left[p] += ship - sold;
                    if (ship > 0) shipment.Lines.Add(new DistributorShipmentLine { ProductId = p, Quantity = ship });
                }
                db.DistributorShipments.Add(shipment);
                count++;
                // Tháng đang chạy: nhà phân phối báo số tới hôm qua để chuỗi hàng có đủ bốn tầng
                var monthEnd = m.AddMonths(1).AddDays(-1);
                var last = monthEnd < today ? monthEnd : today.AddDays(-1);
                if (m < start || last < m) continue;
                var report = new DistributorSalesReport { DistributorId = d, FromDate = m, ToDate = last, ReceivedOn = last.AddDays(3) < today ? last.AddDays(3) : today, CreatedById = adminId };
                foreach (var (p, qty) in moved) report.Lines.Add(new DistributorSalesReportLine { ProductId = p, Quantity = (int)(qty * other) });
                db.DistributorSalesReports.Add(report);
                count++;
            }
        }
        await db.SaveChangesAsync();
        return count + await AddLegacyAsync(growths, products, reps, outlets, start, adminId, now);
    }

    /// <summary>Sổ cũ theo tháng (như nạp từ Excel) từ đầu năm kia tới khi bắt đầu dùng phần mềm, để màn Thị trường so được nhiều năm.</summary>
    private async Task<int> AddLegacyAsync(double[] growths, Product[] products, List<AppUser> reps, Dictionary<Guid, List<DemoOutlet>> outlets, DateOnly start, Guid createdBy, DateTime now)
    {
        var random = new Random(3);
        var batch = new ImportBatch { Kind = ImportKind.LegacyOutlets, FileName = "so-cu-minh-hoa.xlsx", CreatedById = createdBy, CreatedAtUtc = now, CommittedAtUtc = now };
        db.ImportBatches.Add(batch);
        await db.SaveChangesAsync();
        (Product Product, double Share)[] mix = [(products[0], .38), (products[2], .33), (products[3], .29)];
        for (var m = new DateOnly(start.Year - 1, 1, 1); m < start; m = m.AddMonths(1))
        {
            // Quanh Tết bán nhiều hơn
            var season = m.Month is 1 or 2 ? 1.12 : 1;
            for (var i = 0; i < reps.Count; i++)
                foreach (var o in outlets[reps[i].Id])
                    foreach (var (p, share) in mix)
                    {
                        var qty = (int)(82 * share * season * (m.Year < start.Year ? 0.96 : 1) / growths[i / 2] * (0.8 + 0.4 * random.NextDouble()));
                        if (qty > 0) db.LegacyMonthlySales.Add(new LegacyMonthlySale { OutletId = o.Id, Month = m, ProductId = p.Id, Quantity = qty, VisitCount = 4, ImportBatchId = batch.Id });
                    }
            batch.CommittedCount = outlets.Values.Sum(l => l.Count);
            await db.SaveChangesAsync();
            foreach (var e in db.ChangeTracker.Entries<LegacyMonthlySale>().ToList()) e.State = EntityState.Detached;
        }
        return batch.CommittedCount;
    }
}
