using FieldSalesDms.Web.Domain;
using FieldSalesDms.Web.Services;

namespace FieldSalesDms.Tests.M4;

/// <summary>Hàm gắn cờ thuần (không CSDL). Điểm bán tại (21.0, 105.0), bán kính 200 m, giờ lập 10:00 VN.</summary>
public class VisitFlagTests
{
    private static readonly DateTime At = M4Data.Now;

    private static FlagContext Ctx(double? lat = 21.0, double? lng = 105.0, double? accuracy = 10, EntryMode mode = EntryMode.OnSite, double? outletLat = 21.0, double? outletLng = 105.0,
        bool inPlan = true, PhotoInfo? photo = null, IReadOnlyList<long>? hashes = null, (DateTime, double, double)? previous = null, int sameCoords = 0,
        IReadOnlyList<double?>? lastTwo = null, DateTime? sentAt = null, DateTime? lastSameDevice = null) =>
        new(mode, lat, lng, accuracy, outletLat, outletLng, 200, inPlan, At, At, sentAt, 10, lastSameDevice, previous, 120, sameCoords, lastTwo ?? [], photo, 10, hashes ?? []);

    private static VisitFlags Flags(FlagContext c) => VisitFlagger.Compute(c).Flags;

    [Fact]
    public void BR32_far_from_outlet_flagged_but_saved()
    {
        var r = VisitFlagger.Compute(Ctx(lat: 21.00225));
        Assert.Equal(VisitFlags.FarFromOutlet, r.Flags);
        Assert.Equal(250, r.DistanceMeters);
    }

    [Fact]
    public void BR32_within_radius_not_flagged()
    {
        var r = VisitFlagger.Compute(Ctx(lat: 21.00135));
        Assert.Equal(VisitFlags.None, r.Flags);
        Assert.Equal(150, r.DistanceMeters);
    }

    [Fact]
    public void BR33_no_gps_flagged()
    {
        var r = VisitFlagger.Compute(Ctx(lat: null, lng: null, accuracy: null));
        Assert.Equal(VisitFlags.NoGps, r.Flags);
        Assert.Null(r.DistanceMeters);
    }

    [Fact]
    public void BR34_backfilled_has_no_gps_flags()
    {
        Assert.Equal(VisitFlags.None, Flags(Ctx(lat: null, lng: null, accuracy: null, mode: EntryMode.Backfilled)));
        Assert.Equal(VisitFlags.None, Flags(Ctx(lat: 21.01, mode: EntryMode.Backfilled)));
    }

    [Fact]
    public void BR38_outlet_without_coords_suggests_coords()
    {
        var r = VisitFlagger.Compute(Ctx(outletLat: null, outletLng: null));
        Assert.True(r.SuggestOutletCoords);
        Assert.Equal(VisitFlags.None, r.Flags);
        Assert.False(VisitFlagger.Compute(Ctx(outletLat: null, outletLng: null, mode: EntryMode.Backfilled)).SuggestOutletCoords);
        Assert.False(VisitFlagger.Compute(Ctx(outletLat: null, outletLng: null, lat: null, lng: null)).SuggestOutletCoords);
        Assert.False(VisitFlagger.Compute(Ctx()).SuggestOutletCoords);
    }

    [Fact]
    public void BR16_commune_not_in_plan_flagged_off_plan()
    {
        Assert.Equal(VisitFlags.OffPlan, Flags(Ctx(inPlan: false)));
        Assert.Equal(VisitFlags.None, Flags(Ctx(inPlan: true)));
    }

    [Fact]
    public void BR161_photo_older_than_10_minutes_flagged_stale()
    {
        Assert.Equal(VisitFlags.PhotoStale, Flags(Ctx(photo: new(At.AddMinutes(-15), null, null, null, false))));
        Assert.Equal(VisitFlags.None, Flags(Ctx(photo: new(At.AddMinutes(-8), null, null, null, false))));
    }

    [Fact]
    public void BR161_photo_hash_within_5_bits_flagged_duplicate()
    {
        IReadOnlyList<long> old = [0x0F0F0F0F0F0F0F0F];
        Assert.Equal(VisitFlags.PhotoDuplicate, Flags(Ctx(photo: new(At, null, null, 0x0F0F0F0F0F0F0F1F, false), hashes: old)));
        Assert.Equal(VisitFlags.None, Flags(Ctx(photo: new(At, null, null, 0x0F0F0F0F0F0F0FF0, false), hashes: old)));
    }

    [Fact]
    public void BR161_fallback_capture_flagged() =>
        Assert.Equal(VisitFlags.PhotoFallback, Flags(Ctx(photo: new(At, null, null, null, true))));

    [Fact]
    public void BR161_photo_taken_far_from_outlet_flagged()
    {
        Assert.Equal(VisitFlags.PhotoFarFromOutlet, Flags(Ctx(photo: new(At, 21.003, 105, null, false))));
        Assert.Equal(VisitFlags.None, Flags(Ctx(photo: new(At, 21.001, 105, null, false))));
    }

    [Fact]
    public void BR201_impossible_speed_flagged()
    {
        Assert.Equal(VisitFlags.ImpossibleSpeed | VisitFlags.FarFromOutlet, Flags(Ctx(lat: 21.2, previous: (At.AddMinutes(-5), 21.0, 105.0))));
        Assert.Equal(VisitFlags.None, Flags(Ctx(previous: (At.AddMinutes(-5), 21.01, 105.0)))); // 1,1 km trong 5 phút: 13 km/h
    }

    [Fact]
    public void BR201_third_visit_same_coords_different_outlets_flagged()
    {
        Assert.Equal(VisitFlags.SameCoords, Flags(Ctx(sameCoords: 2)));
        Assert.Equal(VisitFlags.None, Flags(Ctx(sameCoords: 1)));
    }

    [Fact]
    public void BR201_zero_or_repeated_accuracy_flagged_odd()
    {
        Assert.Equal(VisitFlags.OddAccuracy, Flags(Ctx(accuracy: 0)));
        Assert.Equal(VisitFlags.OddAccuracy, Flags(Ctx(accuracy: 15, lastTwo: [15, 15])));
        Assert.Equal(VisitFlags.None, Flags(Ctx(accuracy: 15, lastTwo: [12, 15])));
        Assert.Equal(VisitFlags.None, Flags(Ctx(accuracy: 15, lastTwo: [15])));
    }

    [Fact]
    public void Flag_labels_are_vietnamese_without_internal_names()
    {
        var all = VisitFlagLabels.List((VisitFlags)2047);
        Assert.Equal(11, all.Count);
        Assert.Contains("Xa điểm bán", all);
        Assert.Contains("Giờ máy lệch", all);
        Assert.Equal(["Xa điểm bán", "Nhập bù", "Cần sửa"], VisitFlagLabels.All(VisitFlags.FarFromOutlet, EntryMode.Backfilled, VisitStatus.NeedsFix));
        Assert.Equal("Ngoài kế hoạch", VisitFlagLabels.Vi(VisitFlags.OffPlan));
    }
}
