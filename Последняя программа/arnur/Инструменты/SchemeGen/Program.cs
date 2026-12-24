using StationEditor.Model;

namespace SchemeGen;

// [ДОБАВЛЕНО 14.12.2026] dotnet run -- [папка]  — пишет схемы в папку (по умолчанию Исходники\Станция по схеме\Станции)
// [ДОБАВЛЕНО 24.12.2026] dotnet run -- --draft [папка] [--force] — черновики для конструктора (Копа, Чильбастау) в папку
//   готовая_программа\Редактор_05_11\Станции. Дальше их правит пользователь, поэтому готовый файл не перезаписывается (--force — перезаписать)
static class Program
{
    static int Main(string[] args)
    {
        Console.OutputEncoding = System.Text.Encoding.UTF8;
        string root = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", ".."));
        bool draft = args.Contains("--draft"), force = args.Contains("--force");
        string outDir = args.FirstOrDefault(a => !a.StartsWith("--")) ?? (draft
            ? Path.Combine(root, "готовая_программа", "Редактор_05_11", "Станции")
            : Path.Combine(root, "Исходники", "Станция по схеме", "Станции"));
        var list = draft ? new Func<Builder>[] { Kopa.Make, Chilbastau.Make } : new Func<Builder>[] { KazybekBek.Make, Aksenger.Make, PeregonKopa.Make };
        int bad = 0;
        foreach (var make in list)
        {
            var b = make();
            var st = b.Build();
            Console.WriteLine($"\n===== {b.Name}: клеток {st.Tiles.Count}");
            foreach (var e in b.Errors) { Console.WriteLine("   !! " + e); bad++; }
            st = StationFile.FromJson(StationFile.ToJson(st));   // как при открытии файла
            var routes = RouteFinder.FindRoutes(st);
            foreach (var p in Validator.Validate(st, routes))
            {
                if (p.Level == "err") bad++;
                Console.WriteLine($"   [{p.Level}] {p.Text}");
            }
            foreach (var w in TwoWays.Find(st)) { Console.WriteLine("   !! два пути через участок: " + w); bad++; }
            int sws = st.Tiles.Values.Where(t => t.T == "switch").Select(t => t.Name).Distinct().Count();
            var all = Core.AllSignals(st);
            Console.WriteLine($"   стрелок {sws}, светофоров {all.Count} (поездных {all.Count(s => Core.IsTrainStart(s.Sig.Kind))}, " +
                              $"маневровых {all.Count(s => s.Sig.Kind == "shunt")}, проходных {all.Count(s => s.Sig.Kind == "block")})");
            var path = Path.Combine(outDir, $"Станция {b.Name}.station.json");
            // [24.12.2026] перегон — рядом со своей программой, как «Перегон Жирен-Айгыр»
            if (make == PeregonKopa.Make) path = Path.Combine(root, "Исходники", "Перегон Чильбастау-Копа", "Перегон Чильбастау-Копа.station.json");
            if (draft && !force && File.Exists(path)) { Console.WriteLine("   уже есть, не трогаю: " + path); continue; }
            StationFile.Save(st, path);
            Console.WriteLine("   записано: " + path);
        }
        Console.WriteLine(bad == 0 ? "\nОШИБОК НЕТ" : $"\nОШИБОК: {bad}");
        return bad == 0 ? 0 : 1;
    }
}
