using StationApp.Core;

namespace StationApp.Model;

/// <summary>Вся модель: схема, ядро зависимостей и виртуальные поезда — те же, что у АКЖТ и Алгабаса.
/// Макета Arduino нет — карта проводов пустая.</summary>
public class RailModel
{
    public readonly Interlocking IL = new();
    public readonly HandLayout Layout;
    public readonly TrainSim Trains;
    public readonly HardwareMap Hw = new();

    public RailModel()
    {
        Layout = ThisStation.Build(IL);
        Trains = new TrainSim(IL, Layout.Next);
        Layout.Trains = Trains;
        IL.ComputeAspects();
    }
}
