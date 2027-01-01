using System.Security.Claims;
using System.Text.Json;
using Franchise.Api.Auth;
using Franchise.Api.Data;
using Franchise.Api.Domain;
using Microsoft.EntityFrameworkCore;

namespace Franchise.Api.Modules.Workforce;

public record Lesson(string Title, string Text, string? VideoUrl = null);
public record Question(string Text, List<string> Options, int Answer);
public record QuestionDto(int Index, string Text, IReadOnlyList<string> Options);
public record SaveCourse(string Title, string? Summary, List<string>? Roles, string? CountryCode, bool Required, int? RefreshMonths, int PassPercent,
    List<Lesson> Lessons, List<Question> Quiz, bool Active, int SortOrder);
public record CourseDto(int Id, string Title, string? Summary, IReadOnlyList<string> Roles, string? CountryCode, bool Required, int? RefreshMonths, int PassPercent,
    IReadOnlyList<Lesson> Lessons, IReadOnlyList<Question> Quiz, bool Active, int SortOrder, int Passed, int Tries);
/// <summary>Status: NotStarted, Failed, Done, DueSoon (expires within 30 days) or Expired.</summary>
public record MyCourse(int Id, string Title, string? Summary, bool Required, int Lessons, int Questions, int PassPercent, string Status, DateTimeOffset? PassedAt,
    DateOnly? ValidUntil, int? LastScore);
public record CourseToTake(int Id, string Title, string? Summary, int PassPercent, IReadOnlyList<Lesson> Lessons, IReadOnlyList<QuestionDto> Quiz, MyCourse Status);
public record SubmitQuiz(List<int> Answers);
/// <summary>Wrong lists the questions answered wrongly; the right answers are only shown once the quiz is passed, so a retake still tests.</summary>
public record QuizResult(int Score, bool Passed, int PassPercent, IReadOnlyList<int> Wrong, IReadOnlyList<int>? Correct, MyCourse Status);
public record PersonTraining(int UserId, string Name, string Role, int RequiredDone, int RequiredTotal, IReadOnlyList<CourseCell> Courses);
public record CourseCell(int CourseId, string Status, DateOnly? ValidUntil, int? LastScore);
public record CourseHead(int Id, string Title, bool Required);
public record OutletTraining(int OutletId, string Outlet, int People, int RequiredDone, int RequiredTotal, int Expired, IReadOnlyList<CourseHead> Courses,
    IReadOnlyList<PersonTraining> PeopleRows);

/// <summary>
/// Staff training: short courses with lessons and a quiz, taken on the phone. Head office writes the courses and sees
/// who in every outlet is up to date; managers see their own team. Passes on refresher courses (food safety) expire.
/// </summary>
public static class Training
{
    static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    public const int DueSoonDays = 30;

    static List<Lesson> Lessons(TrainingCourse c) => JsonSerializer.Deserialize<List<Lesson>>(c.Lessons, Json) ?? [];
    static List<Question> Quiz(TrainingCourse c) => JsonSerializer.Deserialize<List<Question>>(c.Quiz, Json) ?? [];
    static List<string> RoleList(TrainingCourse c) => c.Roles.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList();
    static IResult Problem(string message) => Results.ValidationProblem(new Dictionary<string, string[]> { ["course"] = [message] });

    /// <summary>Does this course apply to someone in this role at an outlet in this country?</summary>
    public static bool Applies(TrainingCourse c, string role, string? countryCode) =>
        c.Active && (c.CountryCode is null || c.CountryCode == countryCode) && (c.Roles == "" || RoleList(c).Contains(role));

    /// <summary>Where someone stands on a course, from their tries (any order).</summary>
    public static (string Status, DateTimeOffset? PassedAt, DateOnly? ValidUntil, int? LastScore) StatusOf(TrainingCourse c, IEnumerable<TrainingResult> tries, DateTimeOffset now)
    {
        var mine = tries.Where(t => t.CourseId == c.Id).OrderBy(t => t.At).ToList();
        var last = mine.LastOrDefault();
        var pass = mine.LastOrDefault(t => t.Passed);
        if (pass is null) return (last is null ? "NotStarted" : "Failed", null, null, last?.Score);
        DateOnly? until = c.RefreshMonths is int m ? DateOnly.FromDateTime(pass.At.UtcDateTime).AddMonths(m) : null;
        var today = DateOnly.FromDateTime(now.UtcDateTime);
        var status = until is not DateOnly u ? "Done" : u < today ? "Expired" : u <= today.AddDays(DueSoonDays) ? "DueSoon" : "Done";
        return (status, pass.At, until, last!.Score);
    }

    static bool UpToDate(string status) => status is "Done" or "DueSoon";

    static MyCourse Mine(TrainingCourse c, IEnumerable<TrainingResult> tries, DateTimeOffset now)
    {
        var (status, at, until, score) = StatusOf(c, tries, now);
        return new(c.Id, c.Title, c.Summary, c.Required, Lessons(c).Count, Quiz(c).Count, c.PassPercent, status, at, until, score);
    }

    /// <summary>Starting courses. Placeholder content: head office should replace it with its own standards and local food-safety rules.</summary>
    public static IEnumerable<TrainingCourse> Defaults()
    {
        TrainingCourse C(string title, string summary, string roles, bool required, int? refresh, int order, Lesson[] lessons, Question[] quiz) => new()
        {
            Title = title, Summary = summary, Roles = roles, Required = required, RefreshMonths = refresh, SortOrder = order,
            Lessons = JsonSerializer.Serialize(lessons, Json), Quiz = JsonSerializer.Serialize(quiz, Json),
        };
        return
        [
            C($"Welcome to {Brand.Name}", "Who we are, how we serve guests and what we expect from the team.", "", true, null, 1,
            [
                new("Our story", Hosting.CurrentRestaurant.Value is { IsMain: false } ? $"Head office: tell the story of {Brand.Name} here. Every outlet follows the same recipes and standards, so a guest gets the same meal everywhere." : $"{Brand.Name} serves home-style Himalayan grain dishes, freshly cooked. Every outlet follows the same recipes and standards, so a guest gets the same meal in Kathmandu or Bengaluru."),
                new("Serving guests", "Greet every guest within a minute. Repeat the order back. If something is wrong, say sorry, fix it and tell your manager. Never argue with a guest."),
                new("Your shift", "Clock in on your phone when you arrive at the outlet. Check the rota for your shifts. Tell your manager early if you cannot come."),
            ],
            [
                new("How soon should a guest be greeted?", ["Within a minute", "Within 5 minutes", "When they call you"], 0),
                new("A guest says their food is wrong. What do you do first?", ["Explain why it is right", "Say sorry and fix it", "Ignore it"], 1),
                new("Where do you clock in?", ["On paper", "On your phone at the outlet", "You don't need to"], 1),
            ]),
            C("Food safety basics", "Handwashing, temperatures, storage and cleaning. Refresh every year.", "", true, 12, 2,
            [
                new("Clean hands", "Wash hands with soap and warm water for at least 20 seconds before handling food, after the toilet, after touching raw meat, rubbish or money, and after a break."),
                new("Temperatures", "Keep chilled food at 0 to 5 °C and frozen food at -18 °C or colder. Cook chicken until the middle reaches at least 75 °C. Keep hot food above 63 °C. Never leave food in the 5 to 63 °C danger zone for more than two hours."),
                new("Storage", "Raw meat goes on the bottom shelf, below ready-to-eat food. Label everything with the date it was made or opened. Use the oldest stock first (first in, first out). Throw away anything past its use-by date."),
                new("Cleaning and illness", "Clean and sanitise surfaces after each task. Use separate boards for raw and cooked food. If you have vomiting or diarrhoea, do not come to work until 48 hours after it stops."),
            ],
            [
                new("How long should you wash your hands?", ["5 seconds", "At least 20 seconds", "It doesn't matter"], 1),
                new("What is the right fridge temperature?", ["0 to 5 °C", "8 to 12 °C", "-18 °C"], 0),
                new("Where does raw meat go in the fridge?", ["Top shelf", "Bottom shelf", "Anywhere"], 1),
                new("What temperature must cooked chicken reach in the middle?", ["50 °C", "63 °C", "75 °C"], 2),
                new("You had diarrhoea last night. When can you work?", ["Today if you feel fine", "48 hours after it stops", "After lunch"], 1),
            ]),
            C("Allergens", "The common food allergens and what to tell guests.", "Cook,Cashier,Manager", true, 24, 3,
            [
                new("Common allergens", "Watch for nuts and peanuts, milk, eggs, wheat (gluten), soy, sesame, mustard, fish and shellfish. Our menu notes which dishes contain them."),
                new("When a guest asks", "Never guess. Check the recipe or ask the cook. Tell the kitchen about the allergy on the order. If you are not sure a dish is safe, say so."),
                new("In the kitchen", "Use clean boards, pans and utensils for allergy orders. Wash hands first. Keep the allergy dish apart until it reaches the guest."),
            ],
            [
                new("A guest asks if a dish has nuts and you are not sure. What do you say?", ["Probably not", "I'll check the recipe with the kitchen", "No"], 1),
                new("Which of these is a common allergen?", ["Sesame", "Rice", "Salt"], 0),
                new("What should the kitchen do for an allergy order?", ["Use clean boards and utensils", "Cook it with the other orders", "Nothing special"], 0),
            ]),
            C("Using the till", "Taking orders, payments, refunds and closing the day on the POS.", "Cashier,Manager", false, null, 4,
            [
                new("Taking an order", "Tap dishes on the POS tab, check the basket with the guest, then choose how they pay. Orders go to the kitchen screen as soon as they are paid."),
                new("Payments", "Cash, card and the country's wallets (eSewa, Khalti, Fonepay in Nepal; UPI in India). For wallets, wait until the till shows the payment as received."),
                new("Refunds", $"Only managers can refund. A refund goes back the way the guest paid, or into their {Brand.Name} wallet if they agree."),
            ],
            [
                new("When does an order reach the kitchen?", ["When it is paid", "At the end of the day", "When the guest sits down"], 0),
                new("Who can give a refund?", ["Any cashier", "Only managers", "The cook"], 1),
            ]),
        ];
    }

    public static async Task EnsureDefaultsAsync(AppDb db, DateTimeOffset now)
    {
        if (await db.TrainingCourses.AnyAsync()) return;
        foreach (var c in Defaults()) { c.UpdatedAt = now; db.TrainingCourses.Add(c); }
        await db.SaveChangesAsync();
    }

    static string? Validate(SaveCourse r)
    {
        if (string.IsNullOrWhiteSpace(r.Title)) return "Give the course a title.";
        if (r.CountryCode is not null && !Countries.All.ContainsKey(r.CountryCode)) return "Unknown country.";
        if ((r.Roles ?? []).Any(x => !Roles.OutletStaff.Contains(x))) return $"Roles must be outlet roles ({string.Join(", ", Roles.OutletStaff)}).";
        if (r.PassPercent is < 50 or > 100) return "The pass mark must be between 50% and 100%.";
        if (r.RefreshMonths is < 1 or > 60) return "Refresh between 1 and 60 months, or leave it empty.";
        if (r.Lessons is null || r.Lessons.Count == 0 || r.Lessons.Any(l => string.IsNullOrWhiteSpace(l.Title) || string.IsNullOrWhiteSpace(l.Text))) return "Every lesson needs a title and text.";
        if (r.Lessons.Any(l => l.VideoUrl is { Length: > 0 } v && (!Uri.TryCreate(v, UriKind.Absolute, out var u) || u.Scheme != "https"))) return "Video links must start with https://.";
        if (r.Quiz is null || r.Quiz.Count == 0) return "Add at least one quiz question.";
        if (r.Quiz.Any(q => string.IsNullOrWhiteSpace(q.Text) || q.Options is null || q.Options.Count is < 2 or > 6 || q.Options.Any(string.IsNullOrWhiteSpace)
            || q.Answer < 0 || q.Answer >= q.Options.Count)) return "Every question needs 2 to 6 answers and one marked right.";
        if (r.Lessons.Count > 30 || r.Quiz.Count > 40) return "At most 30 lessons and 40 questions.";
        return null;
    }

    static void Apply(TrainingCourse c, SaveCourse r, DateTimeOffset now)
    {
        string Cut(string s, int n) => s.Trim().Length > n ? s.Trim()[..n] : s.Trim();
        c.Title = Cut(r.Title, 100);
        c.Summary = string.IsNullOrWhiteSpace(r.Summary) ? null : Cut(r.Summary, 300);
        c.Roles = string.Join(",", (r.Roles ?? []).Distinct());
        c.CountryCode = r.CountryCode;
        c.Required = r.Required;
        c.RefreshMonths = r.RefreshMonths;
        c.PassPercent = r.PassPercent;
        c.Lessons = JsonSerializer.Serialize(r.Lessons.Select(l => new Lesson(Cut(l.Title, 120), Cut(l.Text, 4000), string.IsNullOrWhiteSpace(l.VideoUrl) ? null : l.VideoUrl.Trim())), Json);
        c.Quiz = JsonSerializer.Serialize(r.Quiz.Select(q => new Question(Cut(q.Text, 300), q.Options.Select(o => Cut(o, 200)).ToList(), q.Answer)), Json);
        c.Active = r.Active;
        c.SortOrder = r.SortOrder;
        c.UpdatedAt = now;
    }

    /// <summary>Everyone at one or all outlets against the courses that apply to them.</summary>
    static async Task<List<OutletTraining>> ComplianceAsync(AppDb db, int? outletId, DateTimeOffset now)
    {
        await EnsureDefaultsAsync(db, now);
        var courses = await db.TrainingCourses.Where(c => c.Active).OrderBy(c => c.SortOrder).ThenBy(c => c.Id).ToListAsync();
        var outlets = await db.Outlets.Where(o => outletId == null || o.Id == outletId).OrderBy(o => o.Id).ToListAsync();
        var ids = outlets.Select(o => o.Id).ToList();
        var people = await db.Users.Where(u => u.Active && u.KeyHash == null && u.OutletId != null && ids.Contains(u.OutletId.Value)).OrderBy(u => u.DisplayName).ToListAsync();
        var userIds = people.Select(u => u.Id).ToList();
        var tries = (await db.TrainingResults.Where(t => userIds.Contains(t.UserId)).ToListAsync()).ToLookup(t => t.UserId);
        return outlets.Select(o =>
        {
            var mine = courses.Where(c => c.CountryCode is null || c.CountryCode == o.CountryCode).ToList();
            var rows = people.Where(u => u.OutletId == o.Id).Select(u =>
            {
                var cells = mine.Where(c => Applies(c, u.Role, o.CountryCode)).Select(c => (c, s: StatusOf(c, tries[u.Id], now))).ToList();
                return new PersonTraining(u.Id, u.DisplayName, u.Role, cells.Count(x => x.c.Required && UpToDate(x.s.Status)), cells.Count(x => x.c.Required),
                    cells.Select(x => new CourseCell(x.c.Id, x.s.Status, x.s.ValidUntil, x.s.LastScore)).ToList());
            }).ToList();
            return new OutletTraining(o.Id, o.Name, rows.Count, rows.Sum(r => r.RequiredDone), rows.Sum(r => r.RequiredTotal),
                rows.Sum(r => r.Courses.Count(x => x.Status == "Expired")), mine.Select(c => new CourseHead(c.Id, c.Title, c.Required)).ToList(), rows);
        }).ToList();
    }

    public static void Map(IEndpointRouteBuilder app)
    {
        var hq = app.MapGroup("/api/training").WithTags("Training").RequireAuthorization(Access.HeadOfficePolicy);

        hq.MapGet("/courses", async (AppDb db, TimeProvider clock) =>
        {
            await EnsureDefaultsAsync(db, clock.GetUtcNow());
            var courses = await db.TrainingCourses.OrderBy(c => c.SortOrder).ThenBy(c => c.Id).ToListAsync();
            var stats = await db.TrainingResults.GroupBy(t => t.CourseId).Select(g => new { g.Key, Tries = g.Count(), Passed = g.Where(t => t.Passed).Select(t => t.UserId).Distinct().Count() })
                .ToDictionaryAsync(x => x.Key);
            return Results.Ok(courses.Select(c => new CourseDto(c.Id, c.Title, c.Summary, RoleList(c), c.CountryCode, c.Required, c.RefreshMonths, c.PassPercent, Lessons(c), Quiz(c),
                c.Active, c.SortOrder, stats.GetValueOrDefault(c.Id)?.Passed ?? 0, stats.GetValueOrDefault(c.Id)?.Tries ?? 0)));
        });

        hq.MapPost("/courses", async (SaveCourse req, AppDb db, TimeProvider clock) =>
        {
            if (Validate(req) is { } p) return Problem(p);
            var c = new TrainingCourse { Title = "" };
            Apply(c, req, clock.GetUtcNow());
            db.TrainingCourses.Add(c);
            await db.SaveChangesAsync();
            return Results.Created($"/api/training/courses/{c.Id}", new { c.Id });
        });

        hq.MapPut("/courses/{id:int}", async (int id, SaveCourse req, AppDb db, TimeProvider clock) =>
        {
            var c = await db.TrainingCourses.FindAsync(id);
            if (c is null) return Results.NotFound();
            if (Validate(req) is { } p) return Problem(p);
            Apply(c, req, clock.GetUtcNow());
            await db.SaveChangesAsync();
            return Results.NoContent();
        });

        hq.MapGet("/compliance", async (int? outletId, AppDb db, TimeProvider clock) => Results.Ok(await ComplianceAsync(db, outletId, clock.GetUtcNow())));

        app.MapGet("/api/outlets/{outletId:int}/training", async (int outletId, AppDb db, TimeProvider clock) =>
            (await ComplianceAsync(db, outletId, clock.GetUtcNow())).SingleOrDefault() is { } t ? Results.Ok(t) : Results.NotFound())
            .WithTags("Training").ForOutlet(Roles.Manager);

        var me = app.MapGroup("/api/me/training").WithTags("Training").RequireAuthorization();

        async Task<(AppUser? User, string? Country)> WhoAsync(AppDb db, ClaimsPrincipal user)
        {
            var u = await db.Users.FindAsync(user.UserId());
            var country = u?.OutletId is int o ? (await db.Outlets.FindAsync(o))?.CountryCode : null;
            return (u, country);
        }

        me.MapGet("/", async (AppDb db, ClaimsPrincipal user, TimeProvider clock) =>
        {
            var now = clock.GetUtcNow();
            await EnsureDefaultsAsync(db, now);
            var (u, country) = await WhoAsync(db, user);
            if (u?.OutletId is null) return Results.Ok(Array.Empty<MyCourse>());
            var tries = await db.TrainingResults.Where(t => t.UserId == u.Id).ToListAsync();
            var courses = (await db.TrainingCourses.OrderBy(c => c.SortOrder).ThenBy(c => c.Id).ToListAsync()).Where(c => Applies(c, u.Role, country));
            return Results.Ok(courses.Select(c => Mine(c, tries, now)));
        });

        me.MapGet("/{id:int}", async (int id, AppDb db, ClaimsPrincipal user, TimeProvider clock) =>
        {
            var (u, country) = await WhoAsync(db, user);
            var c = await db.TrainingCourses.FindAsync(id);
            if (u?.OutletId is null || c is null || !Applies(c, u.Role, country)) return Results.NotFound();
            var tries = await db.TrainingResults.Where(t => t.UserId == u.Id && t.CourseId == id).ToListAsync();
            return Results.Ok(new CourseToTake(c.Id, c.Title, c.Summary, c.PassPercent, Lessons(c),
                Quiz(c).Select((q, i) => new QuestionDto(i, q.Text, q.Options)).ToList(), Mine(c, tries, clock.GetUtcNow())));
        });

        me.MapPost("/{id:int}/submit", async (int id, SubmitQuiz req, AppDb db, ClaimsPrincipal user, TimeProvider clock) =>
        {
            var (u, country) = await WhoAsync(db, user);
            var c = await db.TrainingCourses.FindAsync(id);
            if (u?.OutletId is null || c is null || !Applies(c, u.Role, country)) return Results.NotFound();
            var quiz = Quiz(c);
            if (req.Answers is null || req.Answers.Count != quiz.Count) return Problem("Answer every question.");
            var right = quiz.Select((q, i) => req.Answers[i] == q.Answer).Count(x => x);
            var score = quiz.Count == 0 ? 100 : (int)Math.Round(100m * right / quiz.Count, MidpointRounding.AwayFromZero);
            var now = clock.GetUtcNow();
            db.TrainingResults.Add(new TrainingResult { CourseId = id, UserId = u.Id, OutletId = u.OutletId, At = now, Score = score, Passed = score >= c.PassPercent,
                Answers = JsonSerializer.Serialize(req.Answers, Json) });
            await db.SaveChangesAsync();
            var tries = await db.TrainingResults.Where(t => t.UserId == u.Id && t.CourseId == id).ToListAsync();
            var passed = score >= c.PassPercent;
            return Results.Ok(new QuizResult(score, passed, c.PassPercent, quiz.Select((q, i) => (q, i)).Where(x => req.Answers[x.i] != x.q.Answer).Select(x => x.i).ToList(),
                passed ? quiz.Select(q => q.Answer).ToList() : null, Mine(c, tries, now)));
        });
    }
}
