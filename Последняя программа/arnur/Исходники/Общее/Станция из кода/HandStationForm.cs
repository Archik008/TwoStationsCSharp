using StationApp.Core;
using StationApp.Model;
using StationApp.Ui;

namespace StationApp;

/// <summary>Главное окно: общее окно пульта (Ui/StationForm.cs) с видом этой станции.</summary>
class HandStationForm : StationForm
{
    public HandStationForm() : base(ModelHost.Model.Layout.View)
    {
        IsMainWindow = true;
        var v = ModelHost.Model.Layout.View;
        AddLog(L.F("Участков: {0}, стрелок: {1}, светофоров: {2}, маршрутов: поездных {3}, маневровых {4}", v.Sections.Count, v.Switches.Count,
            IL.Signals.Count, v.Routes.Count(r => !r.Shunting), v.Routes.Count(r => r.Shunting)), LogKind.Info);
        foreach (var s in ThisStation.Hello.Concat(ModelHost.Model.Layout.LinkNotes)) AddLog(s, LogKind.Aux);
        // запрос соседа сменить направление — окном; на схеме одного перегона дежурного нет — решают станции
        if (IL.Routes.Count > 0) ModelHost.Dispatch.AskConsent = r => DirectionConsentDialog.Ask(this, r);
        AddLog(L.F("Соседние станции: {0} — поезда переходят к ним, когда они на связи с тем же сервером.", ModelHost.Dispatch.PeerName), LogKind.Aux);
        if (!Environment.GetCommandLineArgs().Contains("--shot")) DispatchLink.StartFromSettings();   // снимок схемы — без сервера
    }
}
