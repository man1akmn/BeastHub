using static BeastHub.App.UI;
using System.Windows.Media.Animation;

namespace BeastHub.App;

public partial class MainWindow
{
    MigrationViewModel? migration;
    internal MigrationViewModel Migration=>migration??=new(vm,macros,new BeastCapabilities(vm.Demo));
    DetectedSource[]? detected;
    string StepName(int step)=>T(
        new[]{"Источник","Исходная мышь","Целевая мышь","Анализ","Предпросмотр","Импорт","Применение","Отчёт"}[step-1],
        new[]{"Source","Source mouse","Target mouse","Analysis","Preview","Import","Apply","Report"}[step-1]);
    string GroupName(Category g)=>T(new[]{"Чувствительность","Производительность","Кнопки","Подсветка","Приложения","Макросы"}[(int)g],g.ToString());
    string StatusName(Compatibility s)=>T(new[]{"Совместимо","Преобразовано","Ручной выбор","Программно","Недоступно","Неизвестно","Нет данных"}[(int)s],
        new[]{"Compatible","Converted","Manual choice","Software only","Unsupported","Unknown","Missing"}[(int)s]);

    void MigrationRender(bool scroll=false)
    {
        if(vm.Page!=Section.Migration)return;
        Render(true);
        if(scroll && Body.Content is ScrollViewer view)
        {
            view.ScrollToTop();
            view.BeginAnimation(OpacityProperty,new DoubleAnimation(.55,1,TimeSpan.FromMilliseconds(165)));
        }
    }

    async void DetectSources()
    {
        detected=[];
        try{detected=await Task.Run(SourceDetector.Scan);}
        catch(Exception){detected=[];}
        if(Migration.Step==1 && IsVisible)MigrationRender();
    }

    async void LoadSource(string? path)
    {
        var m=Migration;
        if(path==null || m.Busy)return;
        m.Busy=true;
        bool ru=vm.State.Language=="ru";
        try
        {
            MigrationRender();
            if(Directory.Exists(path))
            {
                var files=await Task.Run(()=>m.Registry.Folder(path));
                if(files.Length==0)throw new InvalidDataException();
                string? chosen=null;
                var list=Stack(Text(T("До 100 файлов, вложенность до трёх папок.","Up to 100 files, three subfolder levels."),13,"Muted",false,10));
                var modal=HubDialog.Create(this,T("Выбор файла","Choose file"),540);
                foreach(var file in files.Take(100))
                {
                    list.Children.Add(Btn(Text(Path.GetRelativePath(path,file),13),()=>{chosen=file;modal.DialogResult=true;}));
                    list.Children.Add(Space(0,6));
                }
                HubDialog.Frame(modal,Stack(Text(modal.Title,20,"Ink",true,12),new ScrollViewer
                    {MaxHeight=Math.Min(400,SystemParameters.WorkArea.Height-170),Content=list,VerticalScrollBarVisibility=ScrollBarVisibility.Auto}));
                if(modal.ShowDialog()!=true)return;
                path=chosen!;
            }
            var source=await Task.Run(()=>m.Registry.Read(path,ru));
            if(!IsLoaded)return;
            if(source.Data.Profiles.Length+source.Data.Macros.Length==0)
            {
                HubDialog.Info(this,T("Проверьте версию формата и матрицу поддержки.","Check the format version and support matrix."),
                    T("Нет доступных настроек","No settings found"));return;
            }
            m.Open(source);
        }
        catch(Exception)
        {
            if(IsLoaded)HubDialog.Info(this,T("Проверьте тип, версию и размер файла. Если база занята, закройте программу производителя и повторите попытку.",
                "Check the format, version and file size. If busy, close the vendor app and retry."),T("Не удалось прочитать","Cannot read file"));
        }
        finally{m.Busy=false;if(IsLoaded)MigrationRender(true);}
    }

    void ExportPortable(Guid? id=null)
    {
        if(HubFiles.Select(this,T,".bhprofile",id==null?"BeastHub-backup.bhprofile":"BeastHub-profile.bhprofile") is not string path)return;
        vm.Guard(()=>
        {
            PortableFormat.Save(path,UniversalBundle.Export(vm.State,macros.Library,id));
            vm.Message(T("Копия сохранена","Backup saved"));
        });
    }

    void ShowMatrix()
    {
        var body=Stack(Text(T("P профили   D DPI   H частота   B кнопки   M макросы   L RGB",
            "P profiles   D DPI   H polling   B buttons   M macros   L RGB"),13,"Soft",true,8),
            Text(T("Звёздочка означает ограниченную поддержку. Форматы без номера версии определяются по структуре. Подробности в docs/IMPORT.md.",
            "Asterisk indicates limited support. Unversioned formats use structure checks. See docs/IMPORT.md."),13,"Muted",false,12));
        foreach(var s in SourceDetector.Matrix)
        {
            var mode=s.Status=="Unsupported"?"":s.Location==null?T("вручную","manual"):T("авто / вручную","auto / manual");
            var detail=s.Name switch
            {
                "Beast Hub"=>T("Проверен перенос v1. Программы привязываются вручную.","Round-trip tested. Relink applications manually."),
                "Logitech G HUB"=>T("2026.3.880543 · G305, проверены DPI и частота. Кнопки G вручную.","2026.3.880543 · G305 DPI and rate tested. Map G buttons manually."),
                "Logitech Gaming Software"=>T("G700s · образец DAT. Только часть команд.","G700s DAT sample. Limited commands."),
                "Corsair iCUE"=>T("Два XML-образца. Без многозонных эффектов.","Two XML samples. No multi-zone effects."),
                "WLMOUSE"=>T("1.0.2.7 · снимок HID. Нужна мышь или резервная копия.","1.0.2.7 · HID snapshot. Requires mouse or backup."),
                "Razer Synapse"=>T("Проверен XML-макрос. Архивы 3 и 4 не читаются.","Macro XML tested. No v3 or v4 archives."),
                "Redragon"=>T("Образец F13. Только пара событий.","F13 sample. One event pair only."),
                _=>s.Status=="Unsupported"?T("Нужен образец экспорта. Версия не подтверждена.",
                    "Export sample needed. Version unverified."):T("Тестовые данные. Версия не подтверждена.","Synthetic tests. Version unverified.")
            };
            body.Children.Add(Box(Stack(Split(Text(s.Name,14,"Ink",true),Text(s.Status,13,s.Status=="Partial"?"Accent":"Muted")),
                Text(s.Formats+"     "+s.Fields+"     "+mode,13,"Soft"),Text(detail,13,"Muted")),12,"Base",10,8));
        }
        HubDialog.Show(this,T("Поддержка источников","Source support"),body,"OK",width:590);
    }

    void SourcePage(StackPanel panel)
    {
        var m=Migration;
        if(detected==null)DetectSources();
        panel.Children.Add(Box(Stack(Split(Text(T("Перенести настройки","Migrate settings"),20,"Ink",true),
            Btn(T("Форматы","Formats"),ShowMatrix,"Hover","Accent")),Space(0,6),
            Text(T("Выберите экспорт производителя или резервную копию Beast Hub. Проверка выполняется на этом ПК.",
                "Choose a vendor export or Beast Hub backup. Analysis runs locally."),14,"Soft",false,18),
            Strip([Primary(T("Выбрать файл","Choose file"),()=>LoadSource(HubFiles.Select(this,T,m.Registry.Filter))),
                Btn(T("Открыть папку","Open folder"),()=>LoadSource(HubFiles.Select(this,T,directory:true)))])),20,bottom:13));
        if(m.Busy)panel.Children.Add(Text(T("Читаем настройки…","Reading settings…"),14,"Accent",true,10));
        var sources=Stack(Text(T("На этом компьютере","On this computer"),16,"Ink",true,12));
        foreach(var s in detected??[])
        {
            sources.Children.Add(Split(Stack(Text(s.Support.Name+"   "+(s.Version??""),15,"Ink",true,4),
                Text(s.Support.Status+"   ·   "+s.Support.Formats,13,"Muted")),s.Path!=null?
                Btn(T("Открыть","Open"),()=>LoadSource(s.Path)):Text(T("Нет файла","No file"),13,"Muted")));
            sources.Children.Add(Space(0,10));
        }
        if(vm.Connected && vm.Device.Settings!=null && vm.Device.Readable!=0)
            sources.Children.Add(Split(Text(vm.Demo?"Beast X Max · DEMO":"WLMOUSE Beast X Max",15,"Soft"),
                Btn(T("Снимок мыши","Device snapshot"),()=>vm.Guard(()=>
                {m.Open(VendorFiles.FromDevice(vm.Device));MigrationRender(true);}))));
        else sources.Children.Add(Text(T("Для чтения памяти подключите поддерживаемую мышь.","Connect a supported mouse to read its memory."),13,"Muted"));
        panel.Children.Add(Box(sources,20,bottom:13));
        panel.Children.Add(Box(Stack(Text(T("Резервная копия","Portable backup"),16,"Ink",true,6),
            Text(T("Файл .bhprofile включает макросы, назначения и пути к связанным приложениям.",
            "The .bhprofile file includes macros, bindings and linked application paths."),13,"Muted",false,14),
            Strip([Btn(T("Текущий профиль","Current profile"),()=>ExportPortable(vm.State.ActiveId)),
                Btn(T("Все профили","All profiles"),()=>ExportPortable())])),20));
    }
}
