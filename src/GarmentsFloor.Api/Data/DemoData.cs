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

    /// <summary>Every row of the invented factory, ready to be saved.</summary>
    public IReadOnlyList<IRow> Rows => [.. _change.Changes.Select(c => c.Row)];
    private FloorData Data => _change.Data;
    private readonly FloorChange _change;
    public DateTimeOffset Start { get; }
    public DateTimeOffset End { get; }
    public Queue<FutureScan> Future { get; }

    private readonly Random _random = new(7);
    private readonly List<DateOnly> _days = [];

    public DemoData(DateOnly today)
    {
        _change = new(new(), "Garments Floor", FactoryTime.On(today, new(7, 0)));
        _change.Add(new FactorySettings { Name = "Shapla Garments" });
        foreach (var (kind, limit, escalate) in AlertService.Defaults) _change.Add(new AlertRule { Kind = kind, Limit = limit, EscalateAfter = escalate });
        while (!Data.Calendar.IsWorkday(today)) today = today.AddDays(-1);
        for (var day = today; _days.Count <= PastDays; day = day.AddDays(-1)) if (Data.Calendar.IsWorkday(day)) _days.Insert(0, day);
        Start = FactoryTime.On(today, new(14, 20));
        End = FactoryTime.On(today, Data.Shift.End);

        AddUsers();
        AddStyles();
        AddOrders(today);
        AddPeople();
        var scans = Data.Lines.ToList().SelectMany(Sew).OrderBy(s => s.At).ToList();
        foreach (var s in scans.Where(s => s.At <= Start))
        {
            var bundle = Data.Bundles[s.BundleCode];
            bundle.LineId = s.LineId;
            _change.Add(new ScanRow { Id = Data.Scans.Count + 1, ClientId = Guid.NewGuid(), BundleCode = s.BundleCode, Sequence = s.Sequence, OperatorId = Data.Operator(s.OperatorCode).Id, Good = s.Good, Rejected = s.Rejected, At = s.At, SavedBy = "Shirin Sultana" });
        }
        Future = new(scans.Where(s => s.At > Start));
        AddDefects();
        FinishAndPack();
        AddMachines(today);
        AddJobs();
    }

    private void AddUsers()
    {
        (string Mail, Text Name, Role Role)[] people =
        [
            ("manager", new("Farhana Akter", "ফারহানা আক্তার"), Role.Manager),
            ("cutting", new("Jamal Uddin", "জামাল উদ্দিন"), Role.Cutting),
            ("supervisor", new("Shirin Sultana", "শিরিন সুলতানা"), Role.Supervisor),
            ("quality", new("Rakib Hasan", "রাকিব হাসান"), Role.Quality),
            ("accounts", new("Nasrin Jahan", "নাসরিন জাহান"), Role.Accounts),
            ("buyer", new("Ingrid Solberg", "ইনগ্রিড সোলবার্গ"), Role.Buyer),
        ];
        foreach (var (mail, name, role) in people)
        {
            var user = new User { Id = Data.Users.Count + 1, Email = $"{mail}@garments.demo", Name = name, Role = role, Buyer = role == Role.Buyer ? "Nordvik" : null };
            user.PasswordHash = Passwords.Hash(user, Password);
            _change.Add(user);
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
        _change.Add(new Style { Id = Data.Styles.Count + 1, Code = code, Name = name, Operations = [.. steps.Select((s, i) => new StyleOperation((i + 1) * 10, new(s.En, s.Bn), s.Machine, s.Smv, s.Rate * 17 / 10))] });

    private void AddOrders(DateOnly today)
    {
        string[] letters = ["S", "M", "L", "XL", "XXL"];
        string[] waists = ["30", "32", "34", "36", "38"];
        Order("NV-4471", "Nordvik", 1, today.AddDays(12), Colour("Navy", "নেভি", "#25345c", letters, 420, 860, 980, 640, 300), Colour("Bottle green", "বটল গ্রিন", "#1d5a43", letters, 380, 760, 840, 560, 260));
        Order("LM-2093", "Lumo Basics", 2, today.AddDays(9), Colour("White", "সাদা", "#f1f1ec", letters, 700, 1400, 1500, 900, 400), Colour("Black", "কালো", "#26262a", letters, 620, 1200, 1340, 760, 380));
        Order("HB-0815", "Haberland", 3, today.AddDays(7), Colour("Khaki", "খাকি", "#b39b6d", waists, 360, 720, 760, 480, 200), Colour("Olive", "জলপাই", "#6a6b3c", waists, 240, 480, 520, 320, 160));
        Order("NV-4502", "Nordvik", 4, today.AddDays(46), Colour("Heather grey", "হালকা ধূসর", "#a9adb3", letters, 300, 600, 660, 420, 220), Colour("Rust", "মরিচা লাল", "#a4492c", letters, 160, 320, 360, 240, 120));
        Order("LM-2110", "Lumo Basics", 2, today.AddDays(24), Colour("Sky", "আকাশি", "#8db7dc", letters, 520, 1040, 1120, 680, 240), Colour("Coral", "প্রবাল", "#e0705c", letters, 300, 620, 680, 400, 200));
        Order("HB-0830", "Haberland", 3, today.AddDays(30), Colour("Stone", "পাথুরে", "#c9c2b2", waists, 280, 560, 600, 380, 180));

        foreach (var order in Data.Orders.Take(3))
        {
            var cut = FactoryTime.On(_days[0].AddDays(-3), new(9, 30));
            foreach (var colour in order.Colours) OrderService.AddLays(_change, order, colour.Colour.En, CutPlanner.Plan(colour.Sizes, 90, 8));
            // The last lays are still on the plan, so there is something left to cut in the demo.
            foreach (var lay in order.Lays.Take(order.Lays.Count - 2))
            {
                OrderService.CutLay(_change, order, lay, Rolls(lay.Lay.Plies), 20, cut);
                cut = cut.AddMinutes(95);
            }
        }
    }

    private void Order(string number, string buyer, int style, DateOnly shipOn, params ColourQuantity[] colours) =>
        _change.Add(new Order { Id = Data.Orders.Count + 1, Number = number, Buyer = buyer, StyleId = style, ShipOn = shipOn, Colours = colours });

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
            _change.Add(new Line { Id = line, Name = new($"Line {line}", $"লাইন {"০১২৩"[line]}"), OrderId = line, TargetEfficiency = 0.65m });
            for (var i = 0; i < staff[line - 1]; i++)
            {
                var given = first[i % first.Length];
                var family = (given.En is "Rubel" or "Sumon" or "Habib" or "Ripon" ? men : last)[line - 1];
                var person = _change.Add(new Operator { Id = Data.Operators.Count + 1, Code = $"E{Data.Operators.Count + 101}", Name = new($"{given.En} {family.En}", $"{given.Bn} {family.Bn}"), LineId = line, MonthlyWage = 1_400_000 + 50_000 * _random.Next(4),
                    // About every third person has been trained on a second machine.
                    Machines = i % 3 == 0 ? ["lockstitch", "overlock"] : i % 7 == 0 ? ["flatlock"] : [] });
                foreach (var day in _days) if (i < 10 || _random.Next(16) != 0) _change.Add(new Attendance { OperatorId = person.Id, Day = day });
            }
        }
    }

    /// <summary>
    /// Sends the line's bundles down its steps. Time is counted in working minutes across all days, so whatever
    /// is half done in the evening carries on the next morning.
    /// </summary>
    private IEnumerable<FutureScan> Sew(Line line)
    {
        var order = Data.Order(line.OrderId!.Value);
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

        // This morning one person of the slow step was sent to help at the first step. That is why work piles up
        // there, and it is what the seating suggestion should find.
        var helper = seats[style.Operations[slowStep[line.Id - 1]].Sequence][^1];
        helper.Seat = style.Operations[0].Sequence;
        if (!helper.Machines.Contains(style.Operations[0].Machine)) helper.Machines = [.. helper.Machines, style.Operations[0].Machine];

        var minute = 0.0;
        var total = _days.Count * Data.Shift.Minutes;
        foreach (var bundle in Data.Bundles.Values.Where(b => b.OrderId == order.Id).OrderBy(b => b.Number))
        {
            var at = minute;
            // A line needs its first days to get used to a style.
            var learned = new LearningCurve(0.55, 2).At((int)(minute / Data.Shift.Minutes) + 1);
            minute += bundle.Bundle.Pieces / (pace[line.Id - 1] * learned) * 60 * (0.92 + _random.NextDouble() * 0.16);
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
                if (present.Count == 0) { present = seats[step.Sequence]; _change.Add(new Attendance { OperatorId = present[0].Id, Day = day }); }
                yield return new(line.Id, bundle.Code, step.Sequence, present[_random.Next(present.Count)].Code, good, rejected, FactoryTime.On(day, Data.Shift.After(at % Data.Shift.Minutes)));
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
                var chance = scan.OperatorId % 13 == 4 ? 12 : 60;
                if (_random.Next(chance) != 0) continue;
                var found = scan.At.AddMinutes(4);
                var recent = Start - found < TimeSpan.FromHours(6);
                if (found > Start) continue;
                _change.Add(new Defect
                {
                    Id = Data.Defects.Count + 1, BundleCode = bundle.Code, OrderId = bundle.OrderId, LineId = bundle.LineId!.Value, Sequence = scan.Sequence, OperatorId = scan.OperatorId,
                    Type = types[_random.Next(types.Length)], Pieces = _random.Next(1, 4), At = found, ReworkedAt = recent && _random.Next(3) != 0 ? null : found.AddMinutes(25) < Start ? found.AddMinutes(25) : null,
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
                if (finished > 0) Move(order, Stage.Finished, finished, FactoryTime.On(_days[i], new(12, 30)));
                if (packed > 0) Move(order, Stage.Packed, packed, FactoryTime.On(_days[i], new(12, 50)));
            }
        }
        Inspect(1, 1200, 0, 3, 6, 5);
        Inspect(2, 2400, 0, 6, 8, 6);
        Inspect(3, 500, 0, 7, 4, 7);
    }

    private void Inspect(int order, int lot, int critical, int major, int minor, int day)
    {
        var plan = QualityService.PlanFor(lot);
        _change.Add(new Inspection
        {
            Id = Data.Inspections.Count + 1, OrderId = order, Lot = lot, Sample = plan.Sample, Critical = critical, Major = major, MajorAccept = plan.MajorAccept, Minor = minor, MinorAccept = plan.MinorAccept,
            Passed = critical == 0 && major <= plan.MajorAccept && minor <= plan.MinorAccept, Inspector = "Rakib Hasan", At = FactoryTime.On(_days[day], new(16, 10)),
        });
    }

    private void Move(Order order, Stage stage, int pieces, DateTimeOffset at) =>
        _change.Add(new StageEntry { Id = Data.Orders.Sum(o => o.Stages.Count) + 1, OrderId = order.Id, Stage = stage, Pieces = pieces, At = at });

    /// <summary>One machine for every seat. A few are due for service, and one on line 3 keeps breaking down.</summary>
    private void AddMachines(DateOnly today)
    {
        foreach (var line in Data.Lines)
        {
            var style = Data.StyleOf(Data.Order(line.OrderId!.Value));
            var plan = LineBalancer.Balance([.. style.Operations.Select(o => o.ToDomain())], Data.Crew(line.Id).Count());
            foreach (var kind in plan.Stations.SelectMany(s => Enumerable.Repeat(s.Operations[0].Machine, s.Operators)).Where(k => k != "manual"))
            {
                var id = Data.Machines.Count + 1;
                _change.Add(new Machine { Id = id, Code = $"M{id + 100}", Kind = kind, LineId = line.Id, ServiceEveryDays = 45, LastService = today.AddDays(-(id * 7 % 43)) });
            }
        }
        int Machine(int line, int nth) => Data.Machines.Where(m => m.LineId == line).ElementAt(nth).Id;
        var bad = Data.Machine(Machine(3, 2));
        bad.LastService = today.AddDays(-20);
        var old = Data.Machine(Machine(1, 4));
        old.LastService = today.AddDays(-47);
        Stop(3, "machine", _days[2], new(10, 15), 14, bad.Id);
        Stop(1, "power", _days[3], new(15, 5), 11, null);
        Stop(3, "machine", _days[4], new(14, 40), 9, bad.Id);
        Stop(2, "machine", _days[5], new(9, 25), 7, Machine(2, 1));
        Stop(3, "machine", _days[6], new(11, 20), 16, bad.Id);
        Stop(1, "machine", _days[^1], new(9, 40), 12, Machine(1, 1));
        Stop(2, "material", _days[^1], new(11, 5), 18, null);
        Stop(3, "machine", _days[^1], new(14, 12), null, bad.Id);
        _change.Add(new ServiceRecord { Id = 1, MachineId = bad.Id, Day = bad.LastService, Note = "Oiled, new needle bar", By = "Shirin Sultana" });
    }

    private void Stop(int line, string reason, DateOnly day, TimeOnly from, int? minutes, int? machine) => _change.Add(new Stoppage
    {
        Id = Data.Stoppages.Count + 1, LineId = line, Reason = reason, MachineId = machine, From = FactoryTime.On(day, from), To = minutes is { } m ? FactoryTime.On(day, from.AddMinutes(m)) : null,
    });

    /// <summary>Three orders are running, two follow them, and part of one is still waiting for a line.</summary>
    private void AddJobs()
    {
        (int Line, int Order, int Pieces)[] jobs = [(1, 1, 6_000), (1, 4, 2_000), (2, 2, 9_200), (2, 5, 5_800), (3, 3, 4_240), (3, 6, 2_000)];
        foreach (var (line, order, pieces) in jobs)
            _change.Add(new LineJob { Id = Data.Jobs.Count + 1, LineId = line, OrderId = order, Pieces = pieces, Position = Data.Jobs.Count(j => j.LineId == line) });
    }
}
