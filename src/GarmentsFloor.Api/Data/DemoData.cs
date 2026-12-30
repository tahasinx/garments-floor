using GarmentsFloor.Api.Services;
using GarmentsFloor.Domain.Cutting;
using GarmentsFloor.Domain.Sewing;

namespace GarmentsFloor.Api.Data;

/// <summary>A scan the demo factory will make once its clock gets there.</summary>
public sealed record FutureScan(int LineId, string BundleCode, int Sequence, string OperatorCode, int Good, int Rejected, DateTimeOffset At);

/// <summary>
/// An invented factory: eight finished working days and half of today. Every scan goes through the same rules
/// as a real one, so the demo cannot show a state the app itself would refuse.
/// </summary>
public sealed class DemoData
{
    public const string Password = "floor-demo";
    private const int PastDays = 8;

    public FloorData Data { get; } = new();
    public DateTimeOffset Start { get; }
    public DateTimeOffset End { get; }
    public Queue<FutureScan> Future { get; }

    private readonly Random _random = new(7);
    private readonly List<DateOnly> _days = [];

    public DemoData(DateOnly today)
    {
        while (!Data.Calendar.IsWorkday(today)) today = today.AddDays(-1);
        for (var day = today; _days.Count <= PastDays; day = day.AddDays(-1)) if (Data.Calendar.IsWorkday(day)) _days.Insert(0, day);
        Start = FactoryTime.On(today, new(14, 20));
        End = FactoryTime.On(today, Data.Shift.End);

        AddUsers();
        AddStyles();
        AddOrders(today);
        AddPeople();
        var scans = Data.Lines.SelectMany(Sew).OrderBy(s => s.At).ToList();
        foreach (var s in scans.Where(s => s.At <= Start))
        {
            var bundle = Data.Bundles[s.BundleCode];
            bundle.LineId = s.LineId;
            bundle.Route.Record(s.Sequence, Data.Operator(s.OperatorCode).Id, s.Good, s.Rejected, s.At);
        }
        Future = new(scans.Where(s => s.At > Start));
        AddDefects();
        FinishAndPack();
        AddStoppages(today);
    }

    private void AddUsers()
    {
        (string, Text, Role)[] people =
        [
            ("manager", new("Farhana Akter", "ফারহানা আক্তার"), Role.Manager),
            ("cutting", new("Jamal Uddin", "জামাল উদ্দিন"), Role.Cutting),
            ("supervisor", new("Shirin Sultana", "শিরিন সুলতানা"), Role.Supervisor),
            ("quality", new("Rakib Hasan", "রাকিব হাসান"), Role.Quality),
            ("accounts", new("Nasrin Jahan", "নাসরিন জাহান"), Role.Accounts),
        ];
        foreach (var (mail, name, role) in people)
        {
            var user = new User { Id = Data.Users.Count + 1, Email = $"{mail}@garments.demo", Name = name, Role = role };
            user.PasswordHash = Passwords.Hash(user, Password);
            Data.Users.Add(user);
        }
    }

    private void AddStyles()
    {
        Style("PL-204", new("Piqué polo shirt", "পিকে পোলো শার্ট"),
            ("Join shoulder", "কাঁধ জোড়া", "overlock", 0.90m, 1300), ("Make placket", "প্ল্যাকেট তৈরি", "lockstitch", 2.40m, 3500), ("Attach collar", "কলার লাগানো", "lockstitch", 1.90m, 2800),
            ("Attach sleeve", "হাতা লাগানো", "overlock", 1.60m, 2300), ("Close side seam", "সাইড সেলাই", "overlock", 1.50m, 2200), ("Hem sleeve and bottom", "হাতা ও নিচের হেম", "flatlock", 1.40m, 2000),
            ("Buttonhole and button", "বোতামঘর ও বোতাম", "buttonhole", 1.20m, 1700), ("Trim and check", "সুতা কাটা ও চেক", "manual", 1.10m, 1500));
        Style("TS-118", new("Crew neck T-shirt", "গোল গলা টি-শার্ট"),
            ("Join shoulder", "কাঁধ জোড়া", "overlock", 0.70m, 1000), ("Attach neck rib", "গলার রিব লাগানো", "overlock", 1.10m, 1600), ("Neck top stitch", "গলার টপ সেলাই", "flatlock", 0.80m, 1200),
            ("Attach sleeve", "হাতা লাগানো", "overlock", 1.30m, 1900), ("Close side seam", "সাইড সেলাই", "overlock", 1.20m, 1800), ("Hem sleeve and bottom", "হাতা ও নিচের হেম", "flatlock", 1.30m, 1900), ("Trim and check", "সুতা কাটা ও চেক", "manual", 0.90m, 1200));
        Style("CH-072", new("Chino trousers", "চিনো প্যান্ট"),
            ("Make front pocket", "সামনের পকেট", "lockstitch", 2.80m, 4100), ("Make back pocket", "পেছনের পকেট", "lockstitch", 3.10m, 4600), ("Attach fly and zip", "ফ্লাই ও চেইন লাগানো", "lockstitch", 2.60m, 3900), ("Join side and inseam", "সাইড ও ইনসিম জোড়া", "overlock", 2.40m, 3500),
            ("Attach waistband", "কোমরবন্ধ লাগানো", "lockstitch", 2.70m, 4000), ("Bar tack", "বারট্যাক", "bartack", 1.10m, 1600), ("Hem bottom", "নিচের হেম", "lockstitch", 1.20m, 1800), ("Trim and check", "সুতা কাটা ও চেক", "manual", 1.40m, 1900));
        Style("HD-311", new("Fleece hoodie", "ফ্লিস হুডি"),
            ("Make hood", "হুড তৈরি", "overlock", 2.30m, 3400), ("Attach kangaroo pocket", "ক্যাঙ্গারু পকেট লাগানো", "lockstitch", 2.10m, 3100), ("Join shoulder", "কাঁধ জোড়া", "overlock", 0.90m, 1300), ("Attach hood", "হুড লাগানো", "overlock", 1.80m, 2700),
            ("Attach sleeve", "হাতা লাগানো", "overlock", 1.70m, 2500), ("Close side seam", "সাইড সেলাই", "overlock", 1.60m, 2300), ("Attach cuff and rib", "কাফ ও রিব লাগানো", "overlock", 2.20m, 3200), ("Trim and check", "সুতা কাটা ও চেক", "manual", 1.20m, 1600));
    }

    private void Style(string code, Text name, params (string En, string Bn, string Machine, decimal Smv, int Rate)[] steps) =>
        Data.Styles.Add(new(Data.Styles.Count + 1, code, name, [.. steps.Select((s, i) => new StyleOperation((i + 1) * 10, new(s.En, s.Bn), s.Machine, s.Smv, s.Rate))]));

    private void AddOrders(DateOnly today)
    {
        string[] letters = ["S", "M", "L", "XL", "XXL"];
        string[] waists = ["30", "32", "34", "36", "38"];
        Order("NV-4471", "Nordvik", 1, today.AddDays(12), Colour("Navy", "নেভি", "#25345c", letters, 420, 860, 980, 640, 300), Colour("Bottle green", "বটল গ্রিন", "#1d5a43", letters, 380, 760, 840, 560, 260));
        Order("LM-2093", "Lumo Basics", 2, today.AddDays(5), Colour("White", "সাদা", "#f1f1ec", letters, 700, 1400, 1500, 900, 400), Colour("Black", "কালো", "#26262a", letters, 620, 1200, 1340, 760, 380));
        Order("HB-0815", "Haberland", 3, today.AddDays(7), Colour("Khaki", "খাকি", "#b39b6d", waists, 360, 720, 760, 480, 200), Colour("Olive", "জলপাই", "#6a6b3c", waists, 240, 480, 520, 320, 160));
        Order("NV-4502", "Nordvik", 4, today.AddDays(46), Colour("Heather grey", "হালকা ধূসর", "#a9adb3", letters, 300, 600, 660, 420, 220), Colour("Rust", "মরিচা লাল", "#a4492c", letters, 160, 320, 360, 240, 120));

        foreach (var order in Data.Orders.Take(3))
        {
            var cut = FactoryTime.On(_days[0].AddDays(-3), new(9, 30));
            foreach (var colour in order.Colours) OrderService.AddLays(Data, order, colour.Colour.En, CutPlanner.Plan(colour.Sizes, 90, 8));
            // The last lays are still on the plan, so there is something left to cut in the demo.
            foreach (var lay in order.Lays.Take(order.Lays.Count - 2))
            {
                OrderService.CutLay(Data, order, lay, Rolls(lay.Lay.Plies), 20, cut);
                cut = cut.AddMinutes(95);
            }
        }
    }

    private void Order(string number, string buyer, int style, DateOnly shipOn, params ColourQuantity[] colours) =>
        Data.Orders.Add(new() { Id = Data.Orders.Count + 1, Number = number, Buyer = buyer, StyleId = style, ShipOn = shipOn, Colours = colours });

    private static ColourQuantity Colour(string en, string bn, string swatch, string[] sizes, params int[] pieces) =>
        new(new(en, bn), swatch, [.. sizes.Zip(pieces, (s, p) => new SizeQuantity(s, p))]);

    private List<RollInLay> Rolls(int plies)
    {
        var rolls = new List<RollInLay>();
        while (plies > 0)
        {
            var take = plies < 50 ? plies : 40;
            rolls.Add(new($"R{_random.Next(1000, 9999)}", _random.Next(5) == 0 ? "B" : "A", take));
            plies -= take;
        }
        return rolls;
    }

    private void AddPeople()
    {
        Text[] first = [new("Rina", "রিনা"), new("Salma", "সালমা"), new("Kohinoor", "কোহিনুর"), new("Moushumi", "মৌসুমী"), new("Taslima", "তাসলিমা"), new("Beauty", "বিউটি"), new("Shahida", "শাহিদা"), new("Parvin", "পারভিন"), new("Sokhina", "সখিনা"), new("Jesmin", "জেসমিন"),
            new("Rubel", "রুবেল"), new("Sumon", "সুমন"), new("Lipi", "লিপি"), new("Asma", "আসমা"), new("Monira", "মনিরা"), new("Habib", "হাবিব"), new("Nazma", "নাজমা"), new("Ripon", "রিপন"), new("Shilpi", "শিল্পী"), new("Fatema", "ফাতেমা")];
        Text[] last = [new("Begum", "বেগম"), new("Khatun", "খাতুন"), new("Akter", "আক্তার")];
        Text[] men = [new("Mia", "মিয়া"), new("Hossain", "হোসেন"), new("Ali", "আলী")];
        int[] staff = [20, 18, 20];
        for (var line = 1; line <= 3; line++)
        {
            Data.Lines.Add(new() { Id = line, Name = new($"Line {line}", $"লাইন {"০১২৩"[line]}"), OrderId = line, TargetEfficiency = 0.65m });
            for (var i = 0; i < staff[line - 1]; i++)
            {
                var given = first[i % first.Length];
                var family = (given.En is "Rubel" or "Sumon" or "Habib" or "Ripon" ? men : last)[line - 1];
                var person = new Operator(Data.Operators.Count + 1, $"E{Data.Operators.Count + 101}", new($"{given.En} {family.En}", $"{given.Bn} {family.Bn}"), line, 1_400_000 + 50_000 * _random.Next(4));
                Data.Operators.Add(person);
                foreach (var day in _days) if (i < 10 || _random.Next(16) != 0) Data.Attendance.Add((person.Id, day));
            }
        }
    }

    /// <summary>
    /// Sends the line's bundles down its steps. Time is counted in working minutes across all days, so whatever
    /// is half done in the evening carries on the next morning.
    /// </summary>
    private IEnumerable<FutureScan> Sew(Line line)
    {
        var order = Data.Order(line.OrderId);
        var style = Data.StyleOf(order);
        double[] pace = [71, 98, 40];
        int[] slowStep = [2, 5, 1];
        var people = Data.Operators.Where(o => o.LineId == line.Id).ToList();
        var plan = LineBalancer.Balance([.. style.Operations.Select(o => o.ToDomain())], people.Count);
        var seats = new Dictionary<int, List<Operator>>();
        var taken = 0;
        foreach (var station in plan.Stations)
        {
            var here = people.GetRange(taken, station.Operators);
            taken += station.Operators;
            foreach (var step in station.Operations) seats[step.Sequence] = here;
        }

        var minute = 0.0;
        var total = _days.Count * Data.Shift.Minutes;
        var count = 0;
        foreach (var bundle in Data.Bundles.Values.Where(b => b.OrderId == order.Id).OrderBy(b => b.Bundle.Number))
        {
            var at = minute;
            minute += bundle.Bundle.Pieces / pace[line.Id - 1] * 60 * (0.92 + _random.NextDouble() * 0.16);
            var good = bundle.Bundle.Pieces;
            for (var i = 0; i < style.Operations.Count; i++)
            {
                var step = style.Operations[i];
                at += 14 + _random.NextDouble() * 9;
                // Today the slow step falls further behind with every bundle, which is what a bottleneck looks like.
                if (i == slowStep[line.Id - 1]) at += 22 + Math.Max(0, minute - (total - Data.Shift.Minutes)) * 0.16;
                if (at >= total) break;
                var day = _days[(int)(at / Data.Shift.Minutes)];
                var rejected = _random.Next(260) == 0 ? 1 : 0;
                good -= rejected;
                var present = seats[step.Sequence].Where(p => Data.Attendance.Contains((p.Id, day))).ToList();
                if (present.Count == 0) { present = seats[step.Sequence]; Data.Attendance.Add((present[0].Id, day)); }
                yield return new(line.Id, bundle.Code, step.Sequence, present[count++ % present.Count].Code, good, rejected, FactoryTime.On(day, Data.Shift.After(at % Data.Shift.Minutes)));
            }
            if (minute > total) yield break;
        }
    }

    private void AddDefects()
    {
        string[] types = ["brokenStitch", "brokenStitch", "brokenStitch", "skippedStitch", "skippedStitch", "openSeam", "openSeam", "unevenHem", "puckering", "stain", "label"];
        foreach (var bundle in Data.Bundles.Values.Where(b => b.Route.Scans.Count > 0))
        {
            foreach (var scan in bundle.Route.Scans.Where(s => s.Good > 0))
            {
                var chance = scan.OperatorId % 9 == 4 ? 16 : 55;
                if (_random.Next(chance) != 0) continue;
                var found = scan.At.AddMinutes(4);
                var recent = Start - found < TimeSpan.FromHours(3);
                if (found > Start) continue;
                Data.Defects.Add(new()
                {
                    Id = Data.Defects.Count + 1, BundleCode = bundle.Code, OrderId = bundle.OrderId, LineId = bundle.LineId!.Value, Sequence = scan.Sequence, OperatorId = scan.OperatorId,
                    Type = types[_random.Next(types.Length)], Pieces = _random.Next(1, 4), At = found, ReworkedAt = recent && _random.Next(2) == 0 ? null : found.AddMinutes(25) < Start ? found.AddMinutes(25) : null,
                });
            }
        }
    }

    /// <summary>Each day the finishing room irons what was sewn the day before and packs most of what it ironed.</summary>
    private void FinishAndPack()
    {
        foreach (var order in Data.Orders.Take(3))
        {
            var last = Data.StyleOf(order).LastSequence;
            var sewn = Data.Bundles.Values.Where(b => b.OrderId == order.Id).SelectMany(b => b.Route.Scans).Where(s => s.Sequence == last).ToLookup(s => s.At.Day(), s => s.Good);
            for (var i = 1; i < _days.Count; i++)
            {
                var today = i == _days.Count - 1;
                var ready = sewn[_days[i - 1]].Sum();
                var finished = today ? ready * 7 / 10 : ready * 96 / 100;
                var packed = today ? finished * 6 / 10 : finished * 97 / 100;
                if (finished > 0) order.Stages.Add(new(Stage.Finished, finished, FactoryTime.On(_days[i], new(12, 30))));
                if (packed > 0) order.Stages.Add(new(Stage.Packed, packed, FactoryTime.On(_days[i], new(12, 50))));
            }
        }
        Inspect(1, 1200, 0, 5, 9, 5);
        Inspect(2, 2400, 0, 9, 11, 6);
        Inspect(3, 500, 0, 7, 4, 7);
    }

    private void Inspect(int order, int lot, int critical, int major, int minor, int day)
    {
        var plan = QualityService.PlanFor(lot);
        Data.Inspections.Add(new(Data.Inspections.Count + 1, order, lot, plan.Sample, critical, major, plan.MajorAccept, minor, plan.MinorAccept,
            critical == 0 && major <= plan.MajorAccept && minor <= plan.MinorAccept, "Rakib Hasan", FactoryTime.On(_days[day], new(16, 10))));
    }

    private void AddStoppages(DateOnly today)
    {
        Data.Stoppages.Add(new() { LineId = 1, Reason = "machine", From = FactoryTime.On(today, new(9, 40)), To = FactoryTime.On(today, new(9, 52)) });
        Data.Stoppages.Add(new() { LineId = 2, Reason = "material", From = FactoryTime.On(today, new(11, 5)), To = FactoryTime.On(today, new(11, 23)) });
        Data.Stoppages.Add(new() { LineId = 3, Reason = "machine", From = FactoryTime.On(today, new(14, 12)) });
    }
}
