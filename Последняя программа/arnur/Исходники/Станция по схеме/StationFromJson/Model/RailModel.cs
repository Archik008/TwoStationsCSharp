using StationApp.Core;
using StationApp.Scheme;
using Ed = StationEditor.Model;

namespace StationApp.Model;

// =====================================================================
//  ВСЯ МОДЕЛЬ: станция из файла .station.json  [ДОБАВЛЕНО 10.11.2026]
//  Ядро зависимостей (Interlocking), виртуальные поезда — те же, что у АКЖТ и Алгабаса.
//  Макета Arduino у таких станций пока нет — карта проводов пустая (лампы, стрелки, датчики только на экране).
// =====================================================================

public class RailModel
{
    public readonly Interlocking IL = new();
    public readonly JsonLayout Layout;
    public readonly TrainSim Trains;
    public readonly HardwareMap Hw = new();
    /// <summary>Файл схемы, из которого построена станция.</summary>
    public readonly string FilePath;

    public RailModel(string path)
    {
        FilePath = path;
        var st = Ed.StationFile.Load(path);
        // [ДОБАВЛЕНО 13.11.2026] настройка станции рядом со схемой («<схема>.settings.json», окно «Настройка…»)
        var notes = new List<string>();
        var set = SchemeSettings.Load(path, notes);
        Layout = new JsonLayout(IL, st, path, set);
        Layout.Notes.InsertRange(0, notes);
        set.Times.Apply(IL);
        Trains = new TrainSim(IL, Layout.Next);
        Trains.Toward = Layout.Toward;   // [ДОБАВЛЕНО 24.12.2026] взрез: какая стрелка мешает
        Layout.Trains = Trains;
        IL.ComputeAspects();
    }
}
