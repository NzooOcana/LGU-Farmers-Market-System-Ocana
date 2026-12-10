using System;
using System.IO;
using System.Text;
using Spectre.Console;
using Spectre.Console.Rendering;

// ===== INTERFACE =====
public interface IStorage
{
    void Load();
    void Save();
}

// ===== FILE LOCATIONS (inside your current project folder) =====
public static class Paths
{
    public static readonly string Folder = Path.Combine(Directory.GetCurrentDirectory(), "data") + Path.DirectorySeparatorChar;
    public static string Harvests => Path.Combine(Folder, "harvests.txt");
    public static string Users => Path.Combine(Folder, "users.txt");
    public static string Receipts => Path.Combine(Folder, "receipts.txt");
}

// ===== ADDITIONAL CHARGES (small per-kg charges the farmer adds for PLANTING costs) =====
public static class Charges
{
    public static string[] Names = { "Fertilizer", "Pesticide", "Seeds", "Planting labor", "Herbicide", "Irrigation (water)", "Land preparation" };
}

// ===== ABSTRACT CLASS 1: PRODUCE =====
public abstract class Produce
{
    public const decimal SpoilageDiscountRate = 0.05m;

    public int Id { get; set; }
    public string Owner { get; set; } = "";      // username of the farmer
    public string Barangay { get; set; } = "";   // barangay of the farmer
    public string Name { get; set; } = "";
    public double Quantity { get; set; }         // kg
    public double Sold { get; set; }             // kg
    public decimal Price { get; set; }           // per kg
    public DateTime HarvestDate { get; set; }
    public int ShelfLife { get; set; }
    public decimal[] Fees { get; set; } = new decimal[Charges.Names.Length];   // additional charges per kg

    public abstract string Type { get; }
    protected abstract int WarningDays { get; }

    public double Remaining => Quantity - Sold;

    public int DaysLeft() => ShelfLife - (DateTime.Now.Date - HarvestDate.Date).Days;

    public string Status()
    {
        if (Remaining <= 0) return "SOLD OUT";
        int days = DaysLeft();
        if (days < 0) return "SPOILED";
        if (days <= WarningDays) return "NEAR SPOIL";
        return "FRESH";
    }

    public bool HasSpoilageDiscount => Remaining > 0 && Status() == "NEAR SPOIL";

    public decimal EffectivePrice
    {
        get
        {
            if (HasSpoilageDiscount)
            {
                return Math.Round(Price * (1m - SpoilageDiscountRate), 2);
            }
            return Price;
        }
    }

    public decimal RawProduceCost(double qty) => Math.Round((decimal)qty * Price, 2);

    public decimal DiscountAmount(double qty)
    {
        if (HasSpoilageDiscount)
        {
            return Math.Round(RawProduceCost(qty) * SpoilageDiscountRate, 2);
        }
        return 0m;
    }

    public decimal DiscountedProduceCost(double qty) => Math.Round(RawProduceCost(qty) - DiscountAmount(qty), 2);

    // All additional charges added together (per kg)
    public decimal FeesPerKg()
    {
        decimal total = 0;
        for (int i = 0; i < Fees.Length; i++)
        {
            total = total + Fees[i];
        }
        return total;
    }

    // Charge number i for a purchase of qty kg
    public decimal FeeAmount(int i, double qty) => Math.Round((decimal)qty * Fees[i], 2);

    // Sales of this record = discounted produce cost + additional charges for sold kg
    public decimal Sales()
    {
        if (Sold <= 0) return 0m;

        decimal baseCost = RawProduceCost(Sold);
        if (HasSpoilageDiscount)
        {
            baseCost = DiscountedProduceCost(Sold);
        }

        decimal totalFees = 0m;
        for (int i = 0; i < Fees.Length; i++)
        {
            totalFees = totalFees + FeeAmount(i, Sold);
        }
        return baseCost + totalFees;
    }

    public static Produce Create(string type)
    {
        if (type == "Vegetable") return new Vegetable();
        if (type == "Fruit") return new Fruit();
        if (type == "Crop") return new Crop();
        return new Vegetable();
    }
}

public class Vegetable : Produce { public override string Type => "Vegetable"; protected override int WarningDays => 2; }
public class Fruit : Produce { public override string Type => "Fruit"; protected override int WarningDays => 3; }
public class Crop : Produce { public override string Type => "Crop"; protected override int WarningDays => 5; }

// ===== ABSTRACT CLASS 2: USER (each role has its own menu) =====
public abstract class User
{
    public string Username { get; set; } = "";
    public string Password { get; set; } = "";
    public string Barangay { get; set; } = "";

    public abstract string Role { get; }   // FARMER or CUSTOMER
    public abstract void Menu(Inventory inventory, UserList users, string[] barangays);

    public static User Build(string role, string username, string password, string barangay)
    {
        User user;
        if (role == "FARMER")
        {
            user = new Farmer();
        }
        else
        {
            user = new Customer();
        }
        user.Username = username;
        user.Password = password;
        user.Barangay = barangay;
        return user;
    }
}

// ===== INPUT HELPER (error handling: keeps asking until the input is valid) =====
public static class Input
{
    // Capitalizes the first letter of each word
    public static string Capitalize(string text)
    {
        if (text == null || text.Trim() == "") return "";

        string[] words = text.Split(' ');
        string result = "";
        for (int i = 0; i < words.Length; i++)
        {
            string w = words[i].Trim();
            if (w == "") continue;

            string first = w.Substring(0, 1).ToUpper();
            string rest = "";
            if (w.Length > 1)
            {
                rest = w.Substring(1);
            }

            if (result != "")
            {
                result = result + " ";
            }
            result = result + first + rest;
        }
        return result;
    }

    // Commas are removed because the data files are comma-separated
    public static string Text(string prompt, bool autoCaps = false)
    {
        Console.Write(prompt);
        string? s = Console.ReadLine();
        if (s == null) return "";
        string cleaned = s.Replace(",", " ").Trim();
        if (autoCaps)
        {
            return Capitalize(cleaned);
        }
        return cleaned;
    }

    // Reads password input while displaying '*' for each character
    public static string Password(string prompt)
    {
        Console.Write(prompt);
        StringBuilder sb = new StringBuilder();
        while (true)
        {
            ConsoleKeyInfo key = Console.ReadKey(intercept: true);
            if (key.Key == ConsoleKey.Enter)
            {
                Console.WriteLine();
                break;
            }
            if (key.Key == ConsoleKey.Backspace)
            {
                if (sb.Length > 0)
                {
                    sb.Length--;
                    Console.Write("\b \b");
                }
            }
            else if (!char.IsControl(key.KeyChar))
            {
                sb.Append(key.KeyChar);
                Console.Write("*");
            }
        }
        return sb.ToString().Replace(",", " ").Trim();
    }

    // Non-empty password with '*' masking
    public static string RequiredPassword(string prompt)
    {
        string text = "";
        while (text == "")
        {
            text = Password(prompt);
            if (text == "") Console.WriteLine("[Error] This field cannot be empty.");
        }
        return text;
    }

    // Text that cannot be empty
    public static string Required(string prompt, bool autoCaps = false)
    {
        string text = "";
        while (text == "")
        {
            text = Text(prompt, autoCaps);
            if (text == "") Console.WriteLine("[Error] This field cannot be empty.");
        }
        return text;
    }

    // Whole number from min to max (letters, decimals and empty input are rejected)
    public static int Whole(string prompt, int min, int max)
    {
        int value = min - 1;
        while (value < min || value > max)
        {
            try
            {
                value = int.Parse(Text(prompt));
                if (value < min || value > max)
                {
                    Console.WriteLine("[Error] Enter a whole number from " + min + " to " + max + ".");
                }
            }
            catch (FormatException)
            {
                Console.WriteLine("[Error] Please enter a whole number (example: 5). No letters or decimals.");
            }
            catch (OverflowException)
            {
                Console.WriteLine("[Error] That number is too big.");
            }
        }
        return value;
    }

    // Number (decimals allowed) from min to max
    public static double Number(string prompt, double min, double max)
    {
        double value = min - 1;
        while (!(value >= min && value <= max))
        {
            try
            {
                value = double.Parse(Text(prompt));
                if (!(value >= min && value <= max))
                {
                    Console.WriteLine("[Error] Enter a number from " + min + " to " + max + ".");
                }
            }
            catch (FormatException)
            {
                Console.WriteLine("[Error] Please enter a valid number (example: 2.5). No letters.");
            }
            catch (OverflowException)
            {
                Console.WriteLine("[Error] That number is too big.");
            }
        }
        return value;
    }
}

// ===== TABLES (Spectre.Console) =====
public static class Display
{
    // Text padded (or cut) to a fixed width (used by the receipt)
    public static string P(string text, int width) => text.PadRight(width).Substring(0, width);

    // Status cell (plain text avoids terminal ANSI/wrap character splitting)
    private static IRenderable StatusCell(string status)
    {
        string upper = status.ToUpperInvariant();
        if (upper == "SOLD OUT") return new Text("SOLD OUT");
        if (upper == "SPOILED") return new Text("SPOILED");
        if (upper == "NEAR SPOIL") return new Text("NEAR SPOIL");
        return new Text("FRESH");
    }

    // Stock records (without a Graph column). owner = a farmer's username, or "" for ALL farmers.
    public static void Harvests(Inventory inventory, string owner)
    {
        Table table = new Table();
        table.Border(TableBorder.Ascii);
        table.Title("[bold green]STOCK RECORDS[/]");
        table.Caption("quantities in kg, price and fees per kg (5% off when NEAR SPOIL)");
        table.AddColumn("ID");
        table.AddColumn("Farmer");
        table.AddColumn("Barangay");
        table.AddColumn("Produce");
        table.AddColumn("Type");
        table.AddColumn("Date");
        table.AddColumn(new TableColumn("Harvested").RightAligned());
        table.AddColumn(new TableColumn("Sold").RightAligned());
        table.AddColumn(new TableColumn("Left").RightAligned());
        table.AddColumn(new TableColumn("Price").RightAligned());
        table.AddColumn(new TableColumn("Fees").RightAligned());
        table.AddColumn(new TableColumn("Status").NoWrap());

        int shown = 0;
        for (int i = 0; i < inventory.Count; i++)
        {
            Produce p = inventory.Get(i);
            if (owner != "" && p.Owner != owner) continue;

            table.AddRow(
                new Text(p.Id.ToString()),
                new Text(Markup.Escape(p.Owner)),
                new Text(Markup.Escape(p.Barangay)),
                new Text(Markup.Escape(p.Name)),
                new Text(p.Type),
                new Text(p.HarvestDate.ToString("yyyy-MM-dd")),
                new Text(p.Quantity.ToString("F1")),
                new Text(p.Sold.ToString("F1")),
                new Text(p.Remaining.ToString("F1")),
                new Text(p.EffectivePrice.ToString("F2")),
                new Text(p.FeesPerKg().ToString("F2")),
                StatusCell(p.Status())
            );
            shown++;
        }

        if (shown == 0)
        {
            Console.WriteLine("\nNo records to display.");
            return;
        }
        Console.WriteLine();
        AnsiConsole.Write(table);
    }

    // What customers see: produce from ALL farmers that still has stock. Returns how many rows were shown.
    public static int Market(Inventory inventory, string keyword)
    {
        string key = keyword.ToLower();

        Table table = new Table();
        table.Border(TableBorder.Ascii);
        table.Title("[bold green]AVAILABLE PRODUCE[/]");
        table.Caption("available stock in kg, price and fees per kg (5% off when NEAR SPOIL)");
        table.AddColumn("ID");
        table.AddColumn("Farmer");
        table.AddColumn("Barangay");
        table.AddColumn("Produce");
        table.AddColumn("Type");
        table.AddColumn(new TableColumn("Available").RightAligned());
        table.AddColumn(new TableColumn("Price").RightAligned());
        table.AddColumn(new TableColumn("Fees").RightAligned());
        table.AddColumn(new TableColumn("Status").NoWrap());

        int shown = 0;
        for (int i = 0; i < inventory.Count; i++)
        {
            Produce p = inventory.Get(i);
            if (p.Remaining <= 0 || p.Status() == "SPOILED") continue;

            // the keyword can match the produce name, the type or the barangay
            if (key != "" && !p.Name.ToLower().Contains(key) && !p.Type.ToLower().Contains(key) && !p.Barangay.ToLower().Contains(key)) continue;

            table.AddRow(
                new Text(p.Id.ToString()),
                new Text(Markup.Escape(p.Owner)),
                new Text(Markup.Escape(p.Barangay)),
                new Text(Markup.Escape(p.Name)),
                new Text(p.Type),
                new Text(p.Remaining.ToString("F1")),
                new Text(p.EffectivePrice.ToString("F2")),
                new Text(p.FeesPerKg().ToString("F2")),
                StatusCell(p.Status())
            );
            shown++;
        }

        if (shown == 0)
        {
            Console.WriteLine("\nNo available produce found.");
            return 0;
        }
        Console.WriteLine();
        AnsiConsole.Write(table);
        return shown;
    }

    // All registered customers
    public static void Customers(UserList users)
    {
        Table table = new Table();
        table.Border(TableBorder.Ascii);
        table.Title("[bold green]REGISTERED CUSTOMERS[/]");
        table.AddColumn("No.");
        table.AddColumn("Username");
        table.AddColumn("Barangay");

        int shown = 0;
        for (int i = 0; i < users.Count; i++)
        {
            User u = users.Get(i);
            if (u.Role != "CUSTOMER") continue;
            shown++;
            table.AddRow(shown.ToString(), Markup.Escape(u.Username), Markup.Escape(u.Barangay));
        }
        table.Caption("Total customers: " + shown);

        Console.WriteLine();
        AnsiConsole.Write(table);
    }
}

// ===== CHARTS (Spectre.Console) =====
public static class Charts
{
    static Color[] colors = { Color.Green, Color.Yellow, Color.Blue, Color.Red, Color.Aqua, Color.Fuchsia, Color.Orange1 };

    // Sales of one record = discounted produce + additional charges. A record counts in the year it was harvested.
    static decimal SalesOf(Produce p) => p.Sales();

    static int FirstYear(Inventory inventory)
    {
        int first = DateTime.Now.Year;
        for (int i = 0; i < inventory.Count; i++)
        {
            if (inventory.Get(i).HarvestDate.Year < first) first = inventory.Get(i).HarvestDate.Year;
        }
        return first;
    }

    static int LastYear(Inventory inventory)
    {
        int last = DateTime.Now.Year;
        for (int i = 0; i < inventory.Count; i++)
        {
            if (inventory.Get(i).HarvestDate.Year > last) last = inventory.Get(i).HarvestDate.Year;
        }
        return last;
    }

    public static void Menu(Inventory inventory, string[] barangays)
    {
        string choice = "";
        while (choice != "5")
        {
            Console.WriteLine("\n--- MARKET CHARTS ---");
            Console.WriteLine("1. Available Stock Now");
            Console.WriteLine("2. Sales by Year");
            Console.WriteLine("3. Best Sellers by Year");
            Console.WriteLine("4. Sales by Barangay (all years)");
            Console.WriteLine("5. Back");
            choice = Input.Text("Choose a chart: ");

            switch (choice)
            {
                case "1": StockNow(inventory); break;
                case "2": SalesByYear(inventory); break;
                case "3": BestSellers(inventory); break;
                case "4": SalesByBarangay(inventory, barangays); break;
                case "5": break;
                default: Console.WriteLine("\n[Error] Invalid choice. Please select between 1 and 5."); break;
            }
        }
    }

    // Charts 1 and 2: the stock that can still be bought today
    static void StockNow(Inventory inventory)
    {
        string[] names = new string[500];
        double[] totals = new double[500];
        int n = 0;
        double veg = 0, fruit = 0, crop = 0;

        for (int i = 0; i < inventory.Count; i++)
        {
            Produce p = inventory.Get(i);
            if (p.Remaining <= 0 || p.Status() == "SPOILED") continue;

            int found = -1;
            for (int j = 0; j < n; j++)
            {
                if (names[j].Equals(p.Name, StringComparison.OrdinalIgnoreCase)) found = j;
            }
            if (found == -1)
            {
                found = n;
                names[n] = p.Name;
                n++;
            }
            totals[found] += p.Remaining;

            if (p.Type == "Vegetable") veg += p.Remaining;
            else if (p.Type == "Fruit") fruit += p.Remaining;
            else crop += p.Remaining;
        }

        Console.WriteLine();
        AnsiConsole.Write(new Rule("[yellow]Available Stock by Produce (kg)[/]"));
        if (n == 0)
        {
            Console.WriteLine("No stock to chart.");
            return;
        }

        BarChart stockChart = new BarChart().Width(60);
        for (int j = 0; j < n; j++)
        {
            stockChart.AddItem(Markup.Escape(names[j]), Math.Round(totals[j], 1), colors[j % colors.Length]);
        }
        AnsiConsole.Write(stockChart);

        Console.WriteLine();
        AnsiConsole.Write(new Rule("[yellow]Available Stock by Type (kg)[/]"));
        AnsiConsole.Write(new BreakdownChart().Width(60)
            .AddItem("Vegetable", Math.Round(veg, 1), Color.Green)
            .AddItem("Fruit", Math.Round(fruit, 1), Color.Yellow)
            .AddItem("Crop", Math.Round(crop, 1), Color.Blue));
    }

    // Total sales of each year, so the years can be compared
    static void SalesByYear(Inventory inventory)
    {
        int first = FirstYear(inventory);
        int last = LastYear(inventory);

        Console.WriteLine();
        AnsiConsole.Write(new Rule("[yellow]Sales by Year (pesos)[/]"));
        BarChart chart = new BarChart().Width(60);
        int shown = 0;

        for (int year = first; year <= last; year++)
        {
            decimal sales = 0;
            for (int i = 0; i < inventory.Count; i++)
            {
                Produce p = inventory.Get(i);
                if (p.HarvestDate.Year == year) sales += SalesOf(p);
            }
            if (sales <= 0) continue;
            chart.AddItem(year.ToString(), (double)Math.Round(sales, 2), colors[shown % colors.Length]);
            shown++;
        }

        if (shown == 0) Console.WriteLine("No sales to chart yet.");
        else AnsiConsole.Write(chart);
    }

    // Adds up the sales of each produce name for one year and sorts them from highest to lowest.
    // Returns how many different produce names there are.
    static int SalesByProduce(Inventory inventory, int year, string[] names, double[] totals)
    {
        int n = 0;
        for (int i = 0; i < inventory.Count; i++)
        {
            Produce p = inventory.Get(i);
            if (p.HarvestDate.Year != year || p.Sold <= 0) continue;

            int found = -1;
            for (int j = 0; j < n; j++)
            {
                if (names[j].Equals(p.Name, StringComparison.OrdinalIgnoreCase)) found = j;
            }
            if (found == -1)
            {
                found = n;
                names[n] = p.Name;
                totals[n] = 0;
                n++;
            }
            totals[found] += (double)SalesOf(p);
        }

        // simple bubble sort: biggest sales first
        for (int a = 0; a < n - 1; a++)
        {
            for (int b = 0; b < n - 1 - a; b++)
            {
                if (totals[b] < totals[b + 1])
                {
                    double tempTotal = totals[b];
                    totals[b] = totals[b + 1];
                    totals[b + 1] = tempTotal;
                    string tempName = names[b];
                    names[b] = names[b + 1];
                    names[b + 1] = tempName;
                }
            }
        }
        return n;
    }

    // A table with the best seller of every year, then a top 5 chart for the year the user picks
    static void BestSellers(Inventory inventory)
    {
        string[] names = new string[500];
        double[] totals = new double[500];
        int first = FirstYear(inventory);
        int last = LastYear(inventory);

        Table table = new Table();
        table.Border(TableBorder.Ascii);
        table.Title("[bold green]BEST SELLER OF EACH YEAR[/]");
        table.AddColumn("Year");
        table.AddColumn("Best Seller");
        table.AddColumn(new TableColumn("Sales (P)").RightAligned());

        for (int year = first; year <= last; year++)
        {
            int n = SalesByProduce(inventory, year, names, totals);
            if (n == 0) continue;
            table.AddRow(year.ToString(), Markup.Escape(names[0]), totals[0].ToString("F2"));
        }
        Console.WriteLine();
        AnsiConsole.Write(table);

        int chosen = Input.Whole("\nEnter a year to see its top 5 (" + first + " to " + last + "): ", first, last);
        int count = SalesByProduce(inventory, chosen, names, totals);
        if (count == 0)
        {
            Console.WriteLine("\nNo sales recorded in " + chosen + ".");
            return;
        }

        Console.WriteLine();
        AnsiConsole.Write(new Rule("[yellow]Top Sellers of " + chosen + " (pesos)[/]"));
        BarChart chart = new BarChart().Width(60);
        for (int j = 0; j < count && j < 5; j++)
        {
            chart.AddItem(Markup.Escape(names[j]), Math.Round(totals[j], 2), colors[j % colors.Length]);
        }
        AnsiConsole.Write(chart);
        Console.WriteLine("Best sale of " + chosen + ": " + names[0] + " (P" + totals[0].ToString("F2") + ")");
    }

    // Total sales of each barangay, all years together
    static void SalesByBarangay(Inventory inventory, string[] barangays)
    {
        Console.WriteLine();
        AnsiConsole.Write(new Rule("[yellow]Sales by Barangay, all years (pesos)[/]"));
        BarChart chart = new BarChart().Width(60);
        int shown = 0;

        for (int b = 0; b < barangays.Length; b++)
        {
            decimal sales = 0;
            for (int i = 0; i < inventory.Count; i++)
            {
                Produce p = inventory.Get(i);
                if (p.Barangay == barangays[b]) sales += SalesOf(p);
            }
            if (sales <= 0) continue;
            chart.AddItem(Markup.Escape(barangays[b]), (double)Math.Round(sales, 2), colors[shown % colors.Length]);
            shown++;
        }

        if (shown == 0) Console.WriteLine("No sales to chart yet.");
        else AnsiConsole.Write(chart);
    }
}

// ===== SALES REPORT (shown on screen) =====
public static class SalesReport
{
    // Adds 'amount' to 'key' in the arrays, and returns the new count
    private static int AddTotal(string[] keys, decimal[] totals, int count, string key, decimal amount, bool ignoreCase)
    {
        for (int i = 0; i < count; i++)
        {
            bool same = false;
            if (ignoreCase)
            {
                if (keys[i].ToLower() == key.ToLower()) same = true;
            }
            else
            {
                if (keys[i] == key) same = true;
            }

            if (same)
            {
                totals[i] = totals[i] + amount;
                return count;
            }
        }

        keys[count] = key;
        totals[count] = amount;
        return count + 1;
    }

    // Finds the produce with the highest sales and returns "Name (P0.00)"
    private static string GetBestSeller(string[] names, decimal[] totals, int count)
    {
        int best = 0;
        for (int i = 1; i < count; i++)
        {
            if (totals[i] > totals[best])
            {
                best = i;
            }
        }
        return names[best] + " (P" + totals[best].ToString("F2") + ")";
    }

    // owner = a farmer's username, or "" for ALL farmers.   year = 0 for all years.
    public static void Show(Inventory inventory, string owner, int year)
    {
        bool all = (owner == "");

        string who = owner;
        if (all)
        {
            who = "ALL FARMERS";
        }

        string period = year.ToString();
        if (year == 0)
        {
            period = "All years";
        }

        Table table = new Table();
        table.Border(TableBorder.Ascii);
        table.Title("[bold green]SALES REPORT: " + Markup.Escape(who) + " (" + period + ")[/]");
        table.Caption("quantities in kg, price and fees per kg, sales in pesos");
        table.AddColumn("ID");
        if (all)
        {
            table.AddColumn("Farmer");
        }
        table.AddColumn("Produce");
        table.AddColumn("Harvested");
        table.AddColumn(new TableColumn("Sold").RightAligned());
        table.AddColumn(new TableColumn("Price").RightAligned());
        table.AddColumn(new TableColumn("Fees").RightAligned());
        table.AddColumn(new TableColumn("Sales (P)").RightAligned());

        double kg = 0;
        decimal produceSales = 0;
        decimal charges = 0;
        decimal total = 0;
        int shown = 0;

        string[] names = new string[500];
        decimal[] nameTotals = new decimal[500];
        int nameCount = 0;

        string[] owners = new string[200];
        decimal[] ownerTotals = new decimal[200];
        int ownerCount = 0;

        for (int i = 0; i < inventory.Count; i++)
        {
            Produce p = inventory.Get(i);
            if (!all && p.Owner != owner) continue;
            if (year != 0 && p.HarvestDate.Year != year) continue;
            if (p.Sold <= 0) continue;

            decimal sales = p.Sales();

            decimal rowProduce = p.RawProduceCost(p.Sold);
            if (p.HasSpoilageDiscount)
            {
                rowProduce = p.DiscountedProduceCost(p.Sold);
            }

            decimal rowFees = 0m;
            for (int fIdx = 0; fIdx < Charges.Names.Length; fIdx++)
            {
                rowFees = rowFees + p.FeeAmount(fIdx, p.Sold);
            }

            string date = p.HarvestDate.ToString("yyyy-MM-dd");
            if (all)
            {
                table.AddRow(
                    p.Id.ToString(),
                    Markup.Escape(p.Owner),
                    Markup.Escape(p.Name),
                    date,
                    p.Sold.ToString("F1"),
                    p.EffectivePrice.ToString("F2"),
                    p.FeesPerKg().ToString("F2"),
                    sales.ToString("F2")
                );
            }
            else
            {
                table.AddRow(
                    p.Id.ToString(),
                    Markup.Escape(p.Name),
                    date,
                    p.Sold.ToString("F1"),
                    p.EffectivePrice.ToString("F2"),
                    p.FeesPerKg().ToString("F2"),
                    sales.ToString("F2")
                );
            }

            kg = kg + p.Sold;
            produceSales = produceSales + rowProduce;
            charges = charges + rowFees;
            total = total + sales;
            shown++;

            nameCount = AddTotal(names, nameTotals, nameCount, p.Name, sales, true);
            ownerCount = AddTotal(owners, ownerTotals, ownerCount, p.Owner, sales, false);
        }

        if (shown == 0)
        {
            Console.WriteLine("\nNo sales recorded for this report.");
            return;
        }

        Console.WriteLine();
        AnsiConsole.Write(table);
        Console.WriteLine("\nRecords with sales : " + shown);
        Console.WriteLine("Total kg sold      : " + kg.ToString("F1"));
        Console.WriteLine("Produce sales      : P" + produceSales.ToString("F2"));
        Console.WriteLine("Additional charges : P" + charges.ToString("F2"));
        Console.WriteLine("TOTAL SALES        : P" + total.ToString("F2"));
        Console.WriteLine("Best seller        : " + GetBestSeller(names, nameTotals, nameCount));

        if (all)
        {
            Table byFarmer = new Table();
            byFarmer.Border(TableBorder.Ascii);
            byFarmer.Title("[bold green]SALES OF EACH FARMER[/]");
            byFarmer.AddColumn("Farmer");
            byFarmer.AddColumn(new TableColumn("Sales (P)").RightAligned());

            for (int j = 0; j < ownerCount; j++)
            {
                byFarmer.AddRow(Markup.Escape(owners[j]), ownerTotals[j].ToString("F2"));
            }

            Console.WriteLine();
            AnsiConsole.Write(byFarmer);
        }
    }

    // Shows the receipts for THIS farmer (includes both customer orders and walk-in receipts).
    // year = 0 for all years. The receipts are read back from receipts.txt.
    public static void Receipts(string owner, string barangay, int year)
    {
        if (!File.Exists(Paths.Receipts))
        {
            Console.WriteLine("\nNo receipts yet.");
            return;
        }

        try
        {
            string[] lines = File.ReadAllLines(Paths.Receipts);
            string title = "LGU FARMER'S MARKET - RECEIPT";
            string farmerLine = "Farmer     : " + owner + " (" + barangay + ")";
            int shown = 0;
            decimal total = 0;

            for (int i = 1; i < lines.Length; i++)
            {
                if (lines[i].Trim() != title) continue;

                int start = i - 1;
                int end = lines.Length;
                for (int j = i + 1; j < lines.Length; j++)
                {
                    if (lines[j].Trim() == title)
                    {
                        end = j - 1;
                        break;
                    }
                }

                bool mine = false;
                bool yearOk = (year == 0);
                decimal amount = 0;

                for (int k = start; k < end; k++)
                {
                    if (lines[k] == farmerLine)
                    {
                        mine = true;
                    }
                    if (year != 0 && lines[k].StartsWith("Receipt No : " + year))
                    {
                        yearOk = true;
                    }
                    if (lines[k].StartsWith("TOTAL") && lines[k].Length > 41)
                    {
                        decimal parsed = 0;
                        if (decimal.TryParse(lines[k].Substring(41).Trim(), out parsed))
                        {
                            amount = parsed;
                        }
                    }
                }

                if (!mine || !yearOk) continue;

                Console.WriteLine();
                for (int k = start; k < end; k++)
                {
                    if (lines[k].Trim() != "")
                    {
                        Console.WriteLine(lines[k]);
                    }
                }

                total = total + amount;
                shown++;
            }

            if (shown == 0)
            {
                Console.WriteLine("\nNo receipts found for you.");
                return;
            }

            Console.WriteLine("\nReceipts shown    : " + shown);
            Console.WriteLine("Total of receipts : P" + total.ToString("F2"));
        }
        catch (Exception ex)
        {
            Console.WriteLine("[Error] Could not read the receipts: " + ex.Message);
        }
    }
}

// ===== RECEIPT (shown on screen AND saved to receipts.txt) =====
public static class Receipt
{
    public static void Print(User customer, Produce item, double qty, decimal produceCost, decimal total, string payment, decimal discountAmount = 0m)
    {
        string line = new string('=', 50);
        string dash = new string('-', 50);
        string receiptNo = DateTime.Now.ToString("yyyyMMddHHmmss");
        string dateStr = DateTime.Now.ToString("yyyy-MM-dd HH:mm");
        string customerStr = customer.Username + " (" + customer.Barangay + ")";
        string farmerStr = item.Owner + " (" + item.Barangay + ")";

        string body = "Receipt No : " + receiptNo + "\n";
        body = body + "Date       : " + dateStr + "\n";
        body = body + "Customer   : " + customerStr + "\n";
        body = body + "Farmer     : " + farmerStr + "\n";
        body = body + dash + "\n";
        body = body + Display.P("Item", 22) + Display.P("Qty", 10) + Display.P("Rate", 9) + "Amount\n";
        body = body + Display.P(item.Name, 22) + Display.P(qty + " kg", 10) + Display.P(item.EffectivePrice.ToString("F2"), 9) + produceCost.ToString("F2") + "\n";
        if (discountAmount > 0m)
        {
            body = body + Display.P("Spoilage Disc (5%)", 41) + "-" + discountAmount.ToString("F2") + "\n";
        }

        // the farmer's additional charges (only the ones that are not 0)
        for (int i = 0; i < Charges.Names.Length; i++)
        {
            if (item.Fees[i] == 0) continue;
            body = body + Display.P("+ " + Charges.Names[i], 22) + Display.P(qty + " kg", 10) + Display.P(item.Fees[i].ToString("F2"), 9)
                + item.FeeAmount(i, qty).ToString("F2") + "\n";
        }

        body = body + dash + "\n";
        body = body + Display.P("TOTAL", 41) + total.ToString("F2") + "\n";
        body = body + "Payment    : " + payment;

        string fileText = line + "\n        LGU FARMER'S MARKET - RECEIPT\n" + line + "\n" + body + "\n" + line + "\n";

        Console.WriteLine();
        AnsiConsole.Write(new Text(fileText));

        try
        {
            using (StreamWriter writer = File.AppendText(Paths.Receipts))
            {
                writer.WriteLine(fileText);
            }
            Console.WriteLine("Receipt saved to " + Paths.Receipts);
        }
        catch (Exception ex)
        {
            Console.WriteLine("[Error] Could not save the receipt: " + ex.Message);
        }
    }
}

// ===== FILE STORAGE: HARVESTS =====
public class Inventory : IStorage
{
    private Produce[] items = new Produce[500];
    private int count = 0;
    private int nextId = 1;

    public int Count => count;
    public Produce Get(int index) => items[index];

    public void Load()
    {
        count = 0;
        if (!File.Exists(Paths.Harvests))
        {
            return;
        }
        try
        {
            using (StreamReader reader = File.OpenText(Paths.Harvests))
            {
                string? line;
                while ((line = reader.ReadLine()) != null)
                {
                    // Id,Owner,Barangay,Type,Name,Quantity,Sold,Price,HarvestDate,ShelfLife, then one column per additional charge
                    string[] p = line.Split(',');
                    if (p.Length < 10 || count >= items.Length) continue;
                    Produce item = Produce.Create(p[3]);

                    item.Id = int.Parse(p[0]);
                    item.Owner = p[1];
                    item.Barangay = p[2];
                    item.Name = p[4];
                    item.Quantity = double.Parse(p[5]);
                    item.Sold = double.Parse(p[6]);
                    item.Price = decimal.Parse(p[7]);
                    item.HarvestDate = DateTime.Parse(p[8]);
                    item.ShelfLife = int.Parse(p[9]);
                    for (int i = 0; i < Charges.Names.Length && 10 + i < p.Length; i++)
                    {
                        item.Fees[i] = decimal.Parse(p[10 + i]);
                    }

                    items[count] = item;
                    count++;
                    if (item.Id >= nextId) nextId = item.Id + 1;
                }
            }
        }
        catch (Exception ex)
        {
            Console.WriteLine("[Error] Could not read harvests.txt: " + ex.Message);
        }
    }

    public void Save()
    {
        try
        {
            using (StreamWriter writer = File.CreateText(Paths.Harvests))
            {
                for (int i = 0; i < count; i++)
                {
                    Produce p = items[i];
                    string fees = "";
                    for (int j = 0; j < Charges.Names.Length; j++) fees += "," + p.Fees[j];

                    writer.WriteLine(p.Id + "," + p.Owner + "," + p.Barangay + "," + p.Type + "," + p.Name + ","
                        + p.Quantity + "," + p.Sold + "," + p.Price + "," + p.HarvestDate.ToString("yyyy-MM-dd") + "," + p.ShelfLife + fees);
                }
            }
        }
        catch (Exception ex)
        {
            Console.WriteLine("[Error] Could not save harvests.txt: " + ex.Message);
        }
    }

    public void Add(Produce item)
    {
        if (count >= items.Length)
        {
            Console.WriteLine("\n[Error] Inventory is full!");
            return;
        }
        item.Id = nextId;
        nextId++;
        items[count] = item;
        count++;
        Save();
        Console.WriteLine("\n[Success] Harvest logged! (ID " + item.Id + ")");
    }

    // Returns the record with this ID, or null
    public Produce? Find(int id)
    {
        for (int i = 0; i < count; i++)
        {
            if (items[i].Id == id) return items[i];
        }
        return null;
    }

    public void Remove(Produce item)
    {
        for (int i = 0; i < count; i++)
        {
            if (items[i] != item) continue;
            for (int j = i; j < count - 1; j++) items[j] = items[j + 1];
            count--;
            Save();
            Console.WriteLine("\n[Success] Record deleted!");
            return;
        }
    }
}

// ===== FILE STORAGE: ACCOUNTS =====
public class UserList : IStorage
{
    private User[] users = new User[200];
    private int count = 0;
    private string[] barangays;

    public UserList(string[] barangays)
    {
        this.barangays = barangays;
    }

    public int Count => count;
    public User Get(int index) => users[index];

    public void Load()
    {
        count = 0;
        if (File.Exists(Paths.Users))
        {
            try
            {
                using (StreamReader reader = File.OpenText(Paths.Users))
                {
                    string? line;
                    while ((line = reader.ReadLine()) != null)
                    {
                        // Username,Password,Role,Barangay
                        string[] p = line.Split(',');
                        if (p.Length < 4 || count >= users.Length) continue;
                        User user = User.Build(p[2], p[0], p[1], p[3]);
                        users[count] = user;
                        count++;
                    }
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine("[Error] Could not read users.txt: " + ex.Message);
            }
        }

        // First run (or no valid accounts in the file): 5 farmers and 20 customers
        if (count == 0)
        {
            Add(User.Build("FARMER", "farmer1", "farm123", "Tungkil"));
            Add(User.Build("FARMER", "farmer2", "farm123", "Tunghaan"));
            Add(User.Build("FARMER", "farmer3", "farm123", "Cadulawan"));
            Add(User.Build("FARMER", "farmer4", "farm123", "Tubod"));
            Add(User.Build("FARMER", "farmer5", "farm123", "Pakigne"));

            // customer1 ... customer20, spread over the barangays
            for (int i = 1; i <= 20; i++)
            {
                Add(User.Build("CUSTOMER", "customer" + i, "cust123", barangays[(i - 1) % barangays.Length]));
            }
        }
    }

    public void Save()
    {
        try
        {
            using (StreamWriter writer = File.CreateText(Paths.Users))
            {
                for (int i = 0; i < count; i++)
                {
                    writer.WriteLine(users[i].Username + "," + users[i].Password + "," + users[i].Role + "," + users[i].Barangay);
                }
            }
        }
        catch (Exception ex)
        {
            Console.WriteLine("[Error] Could not save users.txt: " + ex.Message);
        }
    }

    public void Add(User user)
    {
        if (count >= users.Length) return;
        users[count] = user;
        count++;
        Save();
    }

    // Returns the user with this username, or null
    public User? Find(string username)
    {
        for (int i = 0; i < count; i++)
        {
            if (users[i].Username.Equals(username, StringComparison.OrdinalIgnoreCase)) return users[i];
        }
        return null;
    }

    public User? Login(string username, string password)
    {
        User? user = Find(username);
        if (user != null && user.Password == password) return user;
        return null;
    }
}

// ===== ROLE 1: FARMER (the admin: manages the produce inventory) =====
public class Farmer : User
{
    public override string Role => "FARMER";

    public override void Menu(Inventory inventory, UserList users, string[] barangays)
    {
        string choice = "";
        while (choice != "9")
        {
            Console.WriteLine("\n=== FARMER (ADMIN) MENU: " + Username + " - " + Barangay + " ===");
            Console.WriteLine("1. Log Harvest");
            Console.WriteLine("2. Record Walk-in Sale");
            Console.WriteLine("3. View My Stock and Spoilage Alerts");
            Console.WriteLine("4. View All Farmers' Stock");
            Console.WriteLine("5. Edit or Delete My Records");
            Console.WriteLine("6. View Customers");
            Console.WriteLine("7. Market Charts");
            Console.WriteLine("8. Sales Report");
            Console.WriteLine("9. Logout");
            choice = Input.Text("Choose an option: ");

            switch (choice)
            {
                case "1": LogHarvest(inventory); break;
                case "2": RecordSale(inventory, users, barangays); break;
                case "3": ViewStock(inventory); break;
                case "4": Display.Harvests(inventory, ""); break;
                case "5": EditOrDelete(inventory); break;
                case "6": Display.Customers(users); break;
                case "7": Charts.Menu(inventory, barangays); break;
                case "8": SalesMenu(inventory); break;
                case "9": Console.WriteLine("\nLogged out."); break;
                default: Console.WriteLine("\n[Error] Invalid choice. Please select between 1 and 9."); break;
            }
        }
    }

    // Additional charges per kg for planting costs (0 = no charge)
    private decimal[] AskFees()
    {
        decimal[] fees = new decimal[Charges.Names.Length];
        Console.WriteLine("\nAdditional charges per kg for PLANTING costs (enter 0 if none):");
        for (int i = 0; i < fees.Length; i++)
        {
            fees[i] = (decimal)Input.Number("  " + Charges.Names[i] + " charge per kg: ", 0, 1000);
        }
        return fees;
    }

    private void LogHarvest(Inventory inventory)
    {
        string[] types = { "Vegetable", "Fruit", "Crop" };
        int type = Input.Whole("Type (1. Vegetable  2. Fruit  3. Crop): ", 1, 3);
        string name = Input.Required("Enter produce name: ", true);
        double qty = Input.Number("Enter quantity harvested (kg): ", 0.01, 100000);
        double price = Input.Number("Enter price per kg: ", 0, 100000);
        int shelf = Input.Whole("Enter shelf-life in days: ", 1, 365);
        decimal[] fees = AskFees();

        Produce item = Produce.Create(types[type - 1]);
        item.Owner = Username;
        item.Barangay = Barangay;
        item.Name = name;
        item.Quantity = qty;
        item.Price = (decimal)price;
        item.ShelfLife = shelf;
        item.Fees = fees;
        item.HarvestDate = DateTime.Now;
        inventory.Add(item);
    }

    // Walk-in sale recorded by the farmer, with total calculation, payment, and receipt output
    private void RecordSale(Inventory inventory, UserList users, string[] barangays)
    {
        Display.Harvests(inventory, Username);
        Produce? item = inventory.Find(Input.Whole("\nEnter the ID of the item sold: ", 1, 1000000));
        if (item == null || item.Owner != Username)
        {
            Console.WriteLine("\n[Error] Item not found in your records.");
            return;
        }
        if (item.Remaining <= 0 || item.Status() == "SPOILED")
        {
            Console.WriteLine("\n[Error] That item is not available for sale.");
            return;
        }

        double qty = Input.Number("Enter quantity sold (kg): ", 0.01, item.Remaining);

        string buyerName = Input.Text("Walk-in buyer name (blank = Walk-in): ", true);
        if (buyerName == "") buyerName = "Walk-in";

        string buyerBarangay = Barangay;
        User? existing = users.Find(buyerName);
        if (existing != null && existing.Role == "CUSTOMER")
        {
            buyerBarangay = existing.Barangay;
        }
        else if (barangays != null && barangays.Length > 0)
        {
            Console.WriteLine("\nBuyer barangay:");
            for (int i = 0; i < barangays.Length; i++)
            {
                Console.WriteLine((i + 1) + ". " + barangays[i]);
            }
            int bChoice = Input.Whole("Choose barangay number: ", 1, barangays.Length);
            buyerBarangay = barangays[bChoice - 1];
        }

        decimal rawCost = item.RawProduceCost(qty);
        decimal discountAmount = item.DiscountAmount(qty);
        decimal produceCost = item.DiscountedProduceCost(qty);
        decimal total = produceCost;
        Console.WriteLine("\nProduce: P" + produceCost.ToString("F2"));
        if (discountAmount > 0m)
        {
            Console.WriteLine("Spoilage alert 5% discount applied (original P" + rawCost.ToString("F2") + ", saved P" + discountAmount.ToString("F2") + ")");
        }
        for (int i = 0; i < Charges.Names.Length; i++)
        {
            if (item.Fees[i] == 0) continue;
            Console.WriteLine("+ " + Charges.Names[i] + ": P" + item.FeeAmount(i, qty).ToString("F2"));
            total = total + item.FeeAmount(i, qty);
        }
        Console.WriteLine("TOTAL TO PAY: P" + total.ToString("F2"));

        Console.WriteLine("Payment method: 1. Cash  2. Online (GCash / Maya / Bank)");
        int method = Input.Whole("Choose payment method: ", 1, 2);
        string payment;
        if (method == 1)
        {
            decimal cash = (decimal)Input.Number("Enter cash given: ", (double)total, 1000000);
            payment = "Cash - paid P" + cash.ToString("F2") + ", change P" + (cash - total).ToString("F2");
        }
        else
        {
            string reference = Input.Required("Enter online reference number: ");
            payment = "Online - ref no. " + reference;
        }

        item.Sold = item.Sold + qty;
        inventory.Save();

        User walkInBuyer = new Customer
        {
            Username = buyerName,
            Barangay = buyerBarangay
        };
        Receipt.Print(walkInBuyer, item, qty, produceCost, total, payment, discountAmount);
    }

    private void ViewStock(Inventory inventory)
    {
        Display.Harvests(inventory, Username);

        decimal sales = 0;
        for (int i = 0; i < inventory.Count; i++)
        {
            Produce p = inventory.Get(i);
            if (p.Owner == Username) sales = sales + p.Sales();
        }
        Console.WriteLine("Total Sales (price + charges): P" + sales.ToString("F2"));
    }

    // Sales report: my own sales, ALL farmers, or my receipts, for one year or for all years
    private void SalesMenu(Inventory inventory)
    {
        Console.WriteLine("\n--- SALES REPORT ---");
        Console.WriteLine("1. My sales");
        Console.WriteLine("2. All farmers' sales");
        Console.WriteLine("3. My receipts");
        int scope = Input.Whole("Choose a report: ", 1, 3);
        int year = Input.Whole("Year (0 = all years): ", 0, 9999);

        if (scope == 1) SalesReport.Show(inventory, Username, year);
        else if (scope == 2) SalesReport.Show(inventory, "", year);
        else SalesReport.Receipts(Username, Barangay, year);
    }

    private void EditOrDelete(Inventory inventory)
    {
        Display.Harvests(inventory, Username);
        Produce? item = inventory.Find(Input.Whole("\nEnter the ID of the record: ", 1, 1000000));
        if (item == null || item.Owner != Username)
        {
            Console.WriteLine("\n[Error] Item not found in your records.");
            return;
        }

        Console.WriteLine("1. Edit Quantity & Price");
        Console.WriteLine("2. Edit Additional Charges");
        Console.WriteLine("3. Delete Record");
        string action = Input.Text("Choose action: ");

        if (action == "1")
        {
            double newQty = Input.Number("Enter new total quantity (kg): ", 0.01, 100000);
            double newPrice = Input.Number("Enter new price per kg: ", 0, 100000);
            if (newQty < item.Sold)
            {
                Console.WriteLine("\n[Error] Quantity cannot be less than the amount already sold.");
                return;
            }
            item.Quantity = newQty;
            item.Price = (decimal)newPrice;
            inventory.Save();
            Console.WriteLine("\n[Success] Record updated!");
        }
        else if (action == "2")
        {
            item.Fees = AskFees();
            inventory.Save();
            Console.WriteLine("\n[Success] Additional charges updated!");
        }
        else if (action == "3")
        {
            inventory.Remove(item);
        }
        else
        {
            Console.WriteLine("\n[Error] Invalid action.");
        }
    }
}

// ===== ROLE 2: CUSTOMER (searches produce, buys, pays, gets a receipt) =====
public class Customer : User
{
    public override string Role => "CUSTOMER";

    public override void Menu(Inventory inventory, UserList users, string[] barangays)
    {
        string choice = "";
        while (choice != "4")
        {
            Console.WriteLine("\n=== CUSTOMER MENU: " + Username + " - " + Barangay + " ===");
            Console.WriteLine("1. Search Available Produce");
            Console.WriteLine("2. Buy Produce");
            Console.WriteLine("3. Market Charts");
            Console.WriteLine("4. Logout");
            choice = Input.Text("Choose an option: ");

            switch (choice)
            {
                case "1":
                    string keyword = Input.Text("Search by produce, type or barangay (blank = show all): ");
                    Display.Market(inventory, keyword);
                    break;
                case "2": Buy(inventory); break;
                case "3": Charts.Menu(inventory, barangays); break;
                case "4": Console.WriteLine("\nLogged out."); break;
                default: Console.WriteLine("\n[Error] Invalid choice. Please select between 1 and 4."); break;
            }
        }
    }

    private void Buy(Inventory inventory)
    {
        // 1. Search and choose the produce
        string keyword = Input.Text("Search produce to buy (blank = show all): ");
        if (Display.Market(inventory, keyword) == 0) return;

        Produce? item = inventory.Find(Input.Whole("\nEnter the ID of the produce to buy: ", 1, 1000000));
        if (item == null || item.Remaining <= 0 || item.Status() == "SPOILED")
        {
            Console.WriteLine("\n[Error] That item is not available.");
            return;
        }

        double qty = Input.Number("Enter quantity to buy (kg): ", 0.01, item.Remaining);

        // 2. Total = discounted produce + the farmer's additional charges
        decimal rawCost = item.RawProduceCost(qty);
        decimal discountAmount = item.DiscountAmount(qty);
        decimal produceCost = item.DiscountedProduceCost(qty);
        decimal total = produceCost;
        Console.WriteLine("\nProduce: P" + produceCost.ToString("F2"));
        if (discountAmount > 0m)
        {
            Console.WriteLine("Spoilage alert 5% discount applied (original P" + rawCost.ToString("F2") + ", saved P" + discountAmount.ToString("F2") + ")");
        }
        for (int i = 0; i < Charges.Names.Length; i++)
        {
            if (item.Fees[i] == 0) continue;
            Console.WriteLine("+ " + Charges.Names[i] + ": P" + item.FeeAmount(i, qty).ToString("F2"));
            total = total + item.FeeAmount(i, qty);
        }
        Console.WriteLine("TOTAL TO PAY: P" + total.ToString("F2"));

        // 3. Payment
        Console.WriteLine("Payment method: 1. Cash  2. Online (GCash / Maya / Bank)");
        int method = Input.Whole("Choose payment method: ", 1, 2);
        string payment;
        if (method == 1)
        {
            decimal cash = (decimal)Input.Number("Enter cash given: ", (double)total, 1000000);
            payment = "Cash - paid P" + cash.ToString("F2") + ", change P" + (cash - total).ToString("F2");
        }
        else
        {
            string reference = Input.Required("Enter online reference number: ");
            payment = "Online - ref no. " + reference;
        }

        // 4. Update the farmer's stock, then print and save the receipt
        item.Sold = item.Sold + qty;
        inventory.Save();
        Receipt.Print(this, item, qty, produceCost, total, payment, discountAmount);
    }
}

// ===== PROGRAM =====
class Program
{
    // The 19 barangays of Minglanilla, Cebu
    static string[] barangays = {
        "Cadulawan", "Calajo-an", "Camp 7", "Camp 8", "Cuanos", "Guindaruhan", "Linao", "Manduang", "Pakigne",
        "Poblacion Ward I", "Poblacion Ward II", "Poblacion Ward III", "Poblacion Ward IV",
        "Tubod", "Tulay", "Tunghaan", "Tungkil", "Tungkop", "Vito"
    };

    static void Main(string[] args)
    {
        Console.OutputEncoding = System.Text.Encoding.UTF8;
        Directory.CreateDirectory(Paths.Folder);

        CreateIfMissing(Paths.Harvests);
        CreateIfMissing(Paths.Users);
        CreateIfMissing(Paths.Receipts);

        Inventory inventory = new Inventory();
        inventory.Load();
        UserList users = new UserList(barangays);
        users.Load();

        string choice = "";
        while (choice != "3")
        {
            Console.WriteLine("\n=== LGU Farmer's Market System ===");
            Console.WriteLine("1. Login");
            Console.WriteLine("2. Register (Farmer or Customer)");
            Console.WriteLine("3. Exit");
            choice = Input.Text("Choose an option: ");

            switch (choice)
            {
                case "1": Login(users, inventory); break;
                case "2": Register(users); break;
                case "3": Console.WriteLine("\nExiting application. Goodbye!"); break;
                default: Console.WriteLine("\n[Error] Invalid choice. Please select between 1 and 3."); break;
            }
        }
    }

    // Creates an empty text file if it does not exist yet
    static void CreateIfMissing(string path)
    {
        if (File.Exists(path)) return;

        try
        {
            using (FileStream fs = File.Create(path)) { }
        }
        catch (Exception ex)
        {
            Console.WriteLine("[Error] Could not create " + Path.GetFileName(path) + ": " + ex.Message);
        }
    }

    static void Login(UserList users, Inventory inventory)
    {
        string username = Input.Text("Username: ");
        string password = Input.Password("Password: ");
        User? user = users.Login(username, password);
        if (user == null)
        {
            Console.WriteLine("\n[Error] Wrong username or password.");
            return;
        }
        Console.WriteLine("\nWelcome, " + user.Username + "!");
        user.Menu(inventory, users, barangays);   // each role shows its own menu
    }

    static void Register(UserList users)
    {
        Console.WriteLine("\n--- REGISTRATION ---");
        Console.WriteLine("1. Farmer (sell produce)");
        Console.WriteLine("2. Customer (buy produce)");
        int type = Input.Whole("Register as: ", 1, 2);

        for (int i = 0; i < barangays.Length; i++)
        {
            Console.WriteLine((i + 1) + ". " + barangays[i]);
        }
        int number = Input.Whole("Choose your barangay number: ", 1, barangays.Length);

        string username = Input.Required("Enter username: ");
        if (users.Find(username) != null)
        {
            Console.WriteLine("\n[Error] That username is already taken.");
            return;
        }
        string password = Input.RequiredPassword("Enter password: ");

        string role = "CUSTOMER";
        if (type == 1) role = "FARMER";

        users.Add(User.Build(role, username, password, barangays[number - 1]));
        Console.WriteLine("\n[Success] Account created! You can now log in.");
    }
}