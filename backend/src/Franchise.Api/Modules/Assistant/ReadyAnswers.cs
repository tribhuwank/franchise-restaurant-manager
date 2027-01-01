using Franchise.Api.Hosting;
using System.Globalization;
using System.Text.RegularExpressions;
using Franchise.Api.Modules.Reporting;

namespace Franchise.Api.Modules.Assistant;

/// <summary>
/// Answers to the everyday questions, written by the app itself from the reports. They work without an AI model, come at once and can't invent a number.
/// Matching is by words, so with a model switched on only the questions the page offers are answered here; anything else goes to the model first.
/// </summary>
public static partial class ReadyAnswers
{
    enum Topic { Todo, Stock, LiveNow, Bookings, Staff, Complaints, Rating, Royalty, Forecast, Prep, WorstDishes, FoodCost, BestDishes, Busiest, SalesToday, Sales }

    /// <summary>The questions the Assistant page offers as buttons. Keep in step with web/packages/ui/src/assistant.tsx.</summary>
    static readonly Dictionary<string, Topic> Offered = new(StringComparer.OrdinalIgnoreCase)
    {
        ["What should I do first today?"] = Topic.Todo,
        ["What needs attention at my outlets?"] = Topic.Todo,
        ["Which stock is low?"] = Topic.Stock,
        ["How are sales going today?"] = Topic.SalesToday,
        ["How do sales compare with the period before?"] = Topic.Sales,
        ["Which dishes sell best?"] = Topic.BestDishes,
        ["Which dishes should I push this week?"] = Topic.BestDishes,
        ["What should we prepare for tomorrow?"] = Topic.Prep,
        ["Who is working now?"] = Topic.Staff,
    };

    // The first that matches wins, so the narrow ones come before the wide ones. A few Nepali and Hindi words are here because people type them.
    static readonly (Regex Words, Topic Topic)[] Topics =
    [
        (StockWords(), Topic.Stock), (BookingWords(), Topic.Bookings), (ComplaintWords(), Topic.Complaints), (RatingWords(), Topic.Rating), (RoyaltyWords(), Topic.Royalty),
        (PrepWords(), Topic.Prep), (ForecastWords(), Topic.Forecast), (CostWords(), Topic.FoodCost), (WorstWords(), Topic.WorstDishes), (BusyWords(), Topic.Busiest),
        (BestWords(), Topic.BestDishes), (StaffWords(), Topic.Staff), (LiveWords(), Topic.LiveNow), (TodoWords(), Topic.Todo), (TodaySalesWords(), Topic.SalesToday), (SalesWords(), Topic.Sales),
    ];

    const RegexOptions O = RegexOptions.IgnoreCase;
    [GeneratedRegex(@"\b(stock|inventory|ingredients?|run(ning)? (out|low)|reorder)\b|स्टक|स्टॉक|सामान", O)] private static partial Regex StockWords();
    [GeneratedRegex(@"\b(bookings?|reservations?|reserved)\b|बुकिङ|बुकिंग", O)] private static partial Regex BookingWords();
    [GeneratedRegex(@"\bcomplain|गुनासो|शिकायत", O)] private static partial Regex ComplaintWords();
    [GeneratedRegex(@"\b(ratings?|stars?|reviews?)\b", O)] private static partial Regex RatingWords();
    [GeneratedRegex(@"\b(royalt(y|ies)|franchise fees?)\b|रोयल्टी|रॉयल्टी", O)] private static partial Regex RoyaltyWords();
    [GeneratedRegex(@"\b(prep|prepare)\b|\bcook (for )?tomorrow\b", O)] private static partial Regex PrepWords();
    [GeneratedRegex(@"\b(forecast|expect(ed)?|next week|tomorrow|predict)\b", O)] private static partial Regex ForecastWords();
    [GeneratedRegex(@"\b(food cost|ingredient cost|margins?|profit(able)?)\b", O)] private static partial Regex CostWords();
    [GeneratedRegex(@"\b(worst|least|slow(est)?|not selling|poor(ly)?)\b", O)] private static partial Regex WorstWords();
    [GeneratedRegex(@"\b(busy|busiest|peak|rush)\b", O)] private static partial Regex BusyWords();
    [GeneratedRegex(@"\b(best|top|popular|most (sold|ordered)|push|promote|dish(es)?|items?)\b", O)] private static partial Regex BestWords();
    [GeneratedRegex(@"\b(staff|working|on shift|clocked|rota|who is (in|here)|team)\b|कर्मचारी", O)] private static partial Regex StaffWords();
    [GeneratedRegex(@"\b(tables?|open orders?|orders? (waiting|open|now|ready)|kitchen|cooking|deliver(y|ies))\b", O)] private static partial Regex LiveWords();
    [GeneratedRegex(@"\b(attention|to.?do|do (first|next|now|today)|urgent|overdue|priorit\w*|problems?)\b|के गर्ने|क्या कर", O)] private static partial Regex TodoWords();
    [GeneratedRegex(@"\b(sales?|orders?|revenue|earn(ed|ings)?|sold|target|doing)\b.*\btoday\b|\btoday\b.*\b(sales?|orders?|revenue|earn(ed|ings)?|sold|target|doing)\b|आज.*(बिक्री|कमाइ)", O)] private static partial Regex TodaySalesWords();
    [GeneratedRegex(@"\b(sales?|revenue|orders?|turnover|earn(ed|ings)?|average bill|compare)\b|बिक्री|कमाइ", O)] private static partial Regex SalesWords();

    /// <summary>What to say when there's no model and none of the topics fit.</summary>
    public static string Menu(bool outlet) => "I couldn't match that to a report. " + (outlet
        ? "I can tell you about: what to do first, today's sales, sales in the last 30 days, best and worst dishes, stock, orders and tables now, bookings, who is working, the forecast and what to prepare, complaints, ratings and royalties."
        : "I can tell you about: what needs attention, sales by outlet, best and worst dishes, ingredient cost, busy times, the forecast, complaints, ratings and royalties.");

    /// <summary>Whether this question can be answered here: only the offered ones when exact, any that match a topic otherwise.</summary>
    static Topic? Find(string question, bool exact) =>
        Offered.TryGetValue(question.Trim(), out var t) ? t : exact ? null : Topics.Where(x => x.Words.IsMatch(question)).Select(x => (Topic?)x.Topic).FirstOrDefault();

    static Part? PartOf(Topic? t) => t switch
    {
        Topic.Stock or Topic.FoodCost => Part.Stock, Topic.Staff => Part.Staff, Topic.Complaints or Topic.Rating => Part.Regulars, Topic.Royalty => Part.Franchise, _ => null,
    };

    /// <summary>A manager's answer, about their own outlet and in its own currency.</summary>
    public static string? For(string question, bool exact, OutletDashboardDto d, InsightsDto i)
    {
        string M(decimal v) => Money(d.Currency, v);
        var o = i.Outlets.FirstOrDefault(x => x.OutletId == d.OutletId);
        var topic = Find(question, exact);
        if (PartOf(topic) is { } part && !Parts.Has(part)) return Parts.Missing(part);
        return topic switch
        {
            Topic.Todo => d.Tasks.Count == 0 ? "Nothing is overdue right now." : "Most pressing first:\n" + List(d.Tasks.Take(8).Select(t => t.Text)),
            Topic.Stock => d.LowStock == 0 ? "No stock is low." : $"{Count(d.LowStock, "item is", "items are")} at or below the reorder point:\n" +
                List(d.Stock.Select(s => $"{s.Ingredient}: {N(s.Quantity)} {s.Unit} left{(s.Out ? ", run out" : "")}. Reorder at {N(s.ReorderAt)} {s.Unit}")) + More(d.LowStock - d.Stock.Count, "Kitchen & stock"),
            Topic.LiveNow => $"Right now {Count(d.Live.Waiting, "order is", "orders are")} waiting, {d.Live.Preparing} cooking and {d.Live.Ready} ready. " +
                $"{d.Live.OpenTables} of {d.Live.Tables} tables are in use{(d.Live.TableCalls > 0 ? $", and {Count(d.Live.TableCalls, "table is", "tables are")} calling" : "")}.",
            Topic.Bookings => d.Live.BookingsLeft == 0 ? "No more bookings today." : $"{Count(d.Live.BookingsLeft, "booking", "bookings")} still to come today. The names and times are on Tables & bookings.",
            Topic.Staff => (d.OnShift.Count == 0 ? "Nobody is clocked in." : $"{Count(d.OnShift.Count, "person is", "people are")} clocked in: {string.Join(", ", d.OnShift.Select(s => $"{s.Name} ({s.Role})"))}.") +
                (d.NotClockedIn.Count == 0 ? "" : $" On the rota now but not clocked in: {string.Join(", ", d.NotClockedIn.Select(s => s.Name))}."),
            Topic.Complaints => Complaints(d.OpenComplaints, d.OverdueComplaints),
            Topic.Rating => d.Rating.Average is { } r ? $"The food is rated {N(r)} of 5, from {Count(d.Rating.Count, "rating", "ratings")} in the last {d.Period.Days} days." : $"No ratings in the last {d.Period.Days} days.",
            Topic.Royalty => d.Royalty.Outstanding == 0 ? "No royalties are waiting to be paid." : $"{M(d.Royalty.Outstanding)} in royalties is unpaid" +
                (d.Royalty.PastDue > 0 ? $", and {M(d.Royalty.PastDue)} of it is past due." : d.Royalty.DueBy is { } by ? $", due by {Day(by)}." : "."),
            Topic.Forecast => o is { } f && f.Forecast.Any(x => x.Sales is not null)
                ? "Expected sales, from the same weekdays in recent weeks:\n" + List(f.Forecast.Where(x => x.Sales is not null).Select(x => $"{x.Weekday} {Day(x.Date)}: about {M(x.Sales!.Value)}")) : NoForecast,
            Topic.Prep => o is { Prep.Count: > 0 } p ? $"For {Day(p.PrepFor)}, going by recent weeks:\n" + List(p.Prep.Take(10).Select(x => $"{x.Name}: {x.Quantity}")) : NoForecast,
            Topic.WorstDishes => Dishes("Sold least", i.Worst, i.Days),
            Topic.FoodCost => FoodCost(i),
            Topic.BestDishes => d.TopDishes.Count == 0 ? NoSales(d.Period.Days) : $"Best sellers in the last {d.Period.Days} days:\n" + List(d.TopDishes.Take(5).Select(x => $"{x.Name}: {x.Quantity} sold, {M(x.Amount)}")) + Pricey(i),
            Topic.Busiest => o?.BusiestTime is { } b ? $"The busiest time is {b}, going by the last {i.Days} days." : NoSales(i.Days),
            Topic.SalesToday => $"Sales today are {M(d.Today.Sales)} from {Count(d.Today.Orders, "order", "orders")}." +
                (d.Today.Target > 0 ? $" That is {N(Math.Round(d.Today.OfTarget * 100))}% of the {M(d.Today.Target)} daily target." : ""),
            Topic.Sales => d.Period.Orders == 0 ? NoSales(d.Period.Days) : $"Sales in the last {d.Period.Days} days are {M(d.Period.Sales)} from {Count(d.Period.Orders, "order", "orders")}, {Change(d.Period.Change)}. The average bill is {M(d.Period.AverageBill)}.",
            _ => null,
        };
    }

    /// <summary>Head office's answer, about every outlet and in the reporting currency.</summary>
    public static string? For(string question, bool exact, FranchiseOpsDto d, InsightsDto i)
    {
        string M(decimal v) => Money(d.ReportingCurrency, v);
        var by = i.Outlets.OrderByDescending(o => o.SalesInr).ToList();
        // Enquirers' names stay on the franchise pages.
        var work = d.Worklist.Where(w => w.Kind != "Lead").ToList();
        var topic = Find(question, exact);
        if (PartOf(topic) is { } part && !Parts.Has(part)) return Parts.Missing(part);
        return topic switch
        {
            Topic.Todo => work.Count == 0 ? "Nothing is overdue at any outlet." : "Most pressing first:\n" + List(work.Take(8).Select(w => (w.Outlet is null ? "" : w.Outlet + ": ") + w.Text)) + More(work.Count - 8, "Franchise operations"),
            Topic.Complaints => Complaints(d.OpenComplaints, d.OverdueComplaints),
            Topic.Rating => by.Any(o => o.Rating is not null) ? $"Food ratings in the last {i.Days} days:\n" + List(by.Where(o => o.Rating is not null).Select(o => $"{o.Outlet}: {N((decimal)o.Rating!.Value)} of 5 from {Count(o.Ratings, "rating", "ratings")}")) : $"No ratings in the last {i.Days} days.",
            Topic.Royalty => d.OutstandingInr == 0 ? "No royalties are waiting to be paid." : $"{M(d.OutstandingInr)} in royalties is unpaid. {M(d.PastDueInr)} of it is past due, at {Count(d.PastDueOutlets, "outlet", "outlets")}.",
            Topic.Forecast or Topic.Prep => i.NextWeekInr is { } n ? $"Sales in the next 7 days should be about {M(n)}:\n" + List(by.Where(o => o.NextWeekInr is not null).Select(o => $"{o.Outlet}: {M(o.NextWeekInr!.Value)}")) : NoForecast,
            Topic.WorstDishes => Dishes("Sold least", i.Worst, i.Days),
            Topic.FoodCost => FoodCost(i),
            Topic.BestDishes => i.Best.Count == 0 ? NoSales(i.Days) : Dishes("Best sellers", i.Best, i.Days) + Pricey(i),
            Topic.Busiest => by.Any(o => o.BusiestTime is not null) ? "Busiest times:\n" + List(by.Where(o => o.BusiestTime is not null).Select(o => $"{o.Outlet}: {o.BusiestTime}")) : NoSales(i.Days),
            Topic.Sales or Topic.SalesToday => i.Orders == 0 ? NoSales(i.Days) : $"Sales in the last {i.Days} days, not counting today, are {M(i.SalesInr)} from {Count(i.Orders, "order", "orders")}, {Change(i.Change)}.\n" +
                List(by.Select(o => $"{o.Outlet}: {M(o.SalesInr)}, {Change(o.Change)}")),
            // Stock, tables, bookings and shifts are each outlet's own.
            Topic.Stock or Topic.LiveNow or Topic.Bookings or Topic.Staff => "Each outlet's manager sees that on their own Assistant page. Ask me about sales, dishes, complaints or royalties at every outlet.",
            _ => null,
        };
    }

    const string NoForecast = "There aren't enough past sales to say yet. The forecast needs sales on the same weekday in recent weeks.";
    static string NoSales(int days) => $"No sales in the last {days} days yet.";
    static string Complaints(int open, int late) => open == 0 ? "No complaints are open." : $"{Count(open, "complaint is", "complaints are")} open, and {late} of them {(late == 1 ? "is" : "are")} past the reply target.";
    static string Dishes(string title, IReadOnlyList<DishInsight> list, int days) => list.Count == 0 ? NoSales(days) : $"{title} in the last {days} days:\n" + List(list.Take(5).Select(x => $"{x.Name}: {x.Quantity} sold"));
    static string FoodCost(InsightsDto i) => i.LowMargin.Count == 0 ? "No dish that sold is known to cost more in ingredients than the target. Dishes without a recipe or ingredient prices can't be checked."
        : "Ingredients cost more than the target share of the price for:\n" + List(i.LowMargin.Take(6).Select(x => $"{x.Name}{(x.FoodShare is { } f ? $": {N(Math.Round(f * 100, 1))}% of the price" : "")}"));
    static string Pricey(InsightsDto i) => i.LowMargin.Count == 0 ? "" : $"\nThese earn less, because their ingredients cost more than the target: {string.Join(", ", i.LowMargin.Take(3).Select(x => x.Name))}.";
    static string List(IEnumerable<string> lines) => string.Join("\n", lines.Select(l => "• " + l));
    static string More(int n, string page) => n > 0 ? $"\nAnd {n} more on {page}." : "";
    static string Count(int n, string one, string many) => $"{n} {(n == 1 ? one : many)}";
    static string N(decimal v) => v.ToString("#,##0.##", CultureInfo.InvariantCulture);
    static string Day(DateOnly d) => d.ToString("d MMM", CultureInfo.InvariantCulture);
    static string Money(string currency, decimal v) => $"{(currency == "NPR" ? "Rs" : "₹")} {v.ToString("#,##0", CultureInfo.InvariantCulture)}";
    static string Change(decimal? c) => c is null ? "with no earlier sales to compare" : c == 0 ? "the same as the period before" : $"{(c < 0 ? "down" : "up")} {N(Math.Abs(Math.Round(c.Value * 100, 1)))}% on the period before";
}
