using static BeastHub.App.UI;

namespace BeastHub.App;

internal static class HubFiles
{
    internal static string? Select(Window owner, Func<string,string,string> t, string extension=".json",string? saveAs=null,bool directory=false)
    {
        bool saving=saveAs!=null;
        var extensions=extension.Split('|');
        bool Matches(string path)=>extensions.Contains(Path.GetExtension(path),StringComparer.OrdinalIgnoreCase);
        var title=directory?t("Выбрать папку","Choose folder"):extensions.Length>1?t("Импорт настроек","Import settings"):saving?t("Сохранить файл","Save file"):extension==".exe"?t("Выбрать приложение","Choose application"):t("Импорт JSON","Import JSON");
        var dialog=HubDialog.Create(owner,title,660);
        var folder=new TextBox();
        var name=new TextBox {Text=saveAs??""};
        var status=Text("",13,"Muted");
        var list=new ListBox { Height=Math.Clamp(SystemParameters.WorkArea.Height-360,120,280),
            Background=B("Side"),Foreground=B("Ink"), BorderThickness=new Thickness(0),
            HorizontalContentAlignment=HorizontalAlignment.Stretch };
        var rowStyle=new Style(typeof(ListBoxItem));
        var rowTemplate=new ControlTemplate(typeof(ListBoxItem));
        var border=new FrameworkElementFactory(typeof(Border));
        border.SetValue(Border.CornerRadiusProperty,new CornerRadius(7));
        border.SetValue(Border.BackgroundProperty,new TemplateBindingExtension(Control.BackgroundProperty));
        var presenter=new FrameworkElementFactory(typeof(ContentPresenter));
        presenter.SetValue(ContentPresenter.ContentProperty,new TemplateBindingExtension(ContentControl.ContentProperty));
        presenter.SetValue(ContentPresenter.ContentTemplateProperty,new TemplateBindingExtension(ContentControl.ContentTemplateProperty));
        border.AppendChild(presenter);
        rowTemplate.VisualTree=border;
        rowStyle.Setters.Add(new Setter(Control.TemplateProperty,rowTemplate));
        rowStyle.Setters.Add(new Setter(Control.BackgroundProperty,B("Clear")));
        var hover=new Trigger{Property=UIElement.IsMouseOverProperty,Value=true};
        hover.Setters.Add(new Setter(Control.BackgroundProperty,B("Hover")));
        rowStyle.Triggers.Add(hover);
        var selectedRow=new Trigger{Property=ListBoxItem.IsSelectedProperty,Value=true};
        selectedRow.Setters.Add(new Setter(Control.BackgroundProperty,B("Selection")));
        selectedRow.Setters.Add(new Setter(Control.ForegroundProperty,B("Accent")));
        rowStyle.Triggers.Add(selectedRow);
        list.ItemContainerStyle=rowStyle;
        ScrollViewer.SetHorizontalScrollBarVisibility(list,ScrollBarVisibility.Disabled);
        var template=new DataTemplate();
        var caption=new FrameworkElementFactory(typeof(TextBlock));
        caption.SetValue(TextBlock.MarginProperty,new Thickness(9,6,9,6));
        caption.SetValue(TextBlock.TextTrimmingProperty,TextTrimming.CharacterEllipsis);
        caption.SetBinding(TextBlock.TextProperty,new System.Windows.Data.Binding(nameof(Item.Label)));
        template.VisualTree=caption;
        list.ItemTemplate=template;
        string current=Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
        int request=0;
        string? selected=null;
        async void Browse(string location)
        {
            int id=++request;
            try
            {
                string path=Path.GetFullPath(location,current);
                status.Text=t("Загрузка…","Loading…");
                var items=await Task.Run(()=>Directory.EnumerateFileSystemEntries(path)
                    .Where(x=>Directory.Exists(x)||!directory && Matches(x))
                    .Select(x=>new Item(x,Directory.Exists(x)))
                    .OrderByDescending(x=>x.Folder).ThenBy(x=>x.Label,StringComparer.CurrentCultureIgnoreCase).ToArray());
                if(request!=id)return;
                current=path;
                folder.Text=current;
                if(!saving)name.Clear();
                list.ItemsSource=items;
                status.Text=items.Length==0?t("Папка пуста","Folder is empty"):string.Join("  ",extensions);
            }
            catch(Exception) { if(id==request){folder.Text=current;status.Text=t("Папка недоступна","Folder unavailable");} }
        }
        void Submit()
        {
            try
            {
                if(folder.Text!=current){Browse(folder.Text);return;}
                if(directory){selected=current;dialog.DialogResult=true;return;}
                if(string.IsNullOrWhiteSpace(name.Text)){status.Text=t("Укажите имя файла","Enter a file name");return;}
                string path=Path.GetFullPath(name.Text.Trim().Trim('"'),current);
                if(Directory.Exists(path)){Browse(path);return;}
                if(saving && !Path.HasExtension(path))path+=extension;
                if(!Matches(path) ||
                    (!saving && !File.Exists(path)) || !Directory.Exists(Path.GetDirectoryName(path)))
                {status.Text=t("Проверьте путь и расширение","Check the path and extension")+"  "+string.Join("  ",extensions);return;}
                if(saving && File.Exists(path) && !HubDialog.Show(dialog,t("Заменить файл?","Replace file?"),
                    Text(path,14,"Soft"),t("Заменить","Replace"),t("Отмена","Cancel")))return;
                selected=path;
                dialog.DialogResult=true;
            }
            catch(Exception){status.Text=t("Некорректный путь","Invalid path");}
        }
        void Choose()
        {
            if(list.SelectedItem is not Item item)return;
            if(item.Folder)Browse(item.FullPath);
            else {name.Text=Path.GetFileName(item.FullPath);Submit();}
        }
        list.SelectionChanged+=(_,_)=>{if(list.SelectedItem is Item {Folder:false} item)name.Text=Path.GetFileName(item.FullPath);};
        list.MouseDoubleClick+=(_,e)=>{if(ItemsControl.ContainerFromElement(list,(DependencyObject)e.OriginalSource) is ListBoxItem)Choose();};
        list.KeyDown+=(_,e)=>{if(e.Key==Key.Enter){e.Handled=true;Choose();}};
        folder.KeyDown+=(_,e)=>{if(e.Key==Key.Enter){e.Handled=true;Browse(folder.Text);}};
        name.KeyDown+=(_,e)=>{if(e.Key==Key.Enter){e.Handled=true;Submit();}};
        var places=Row(Btn(t("Вверх","Up"),()=>Browse(Path.GetDirectoryName(current)??current),pad:10),Space(6),
            Btn(t("Рабочий стол","Desktop"),()=>Browse(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory)),pad:10),Space(6),
            Btn(t("Документы","Documents"),()=>Browse(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments)),pad:10),Space(6),
            Btn(t("Загрузки","Downloads"),()=>Browse(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),"Downloads")),pad:10),
            Space(6),MacroDialogs.Picker(t("Диски","Drives"),Environment.GetLogicalDrives().Select(d=>(d,(Action)(()=>Browse(d))))));
        HubDialog.Frame(dialog,Stack(Text(title,22,"Ink",true,14),places,Space(0,10),folder,Space(0,10),
            Box(list,6,"Side"),Space(0,10),name,Space(0,14),Split(status,Row(Btn(t("Отмена","Cancel"),dialog.Close),Space(8),
                Primary(directory?t("Выбрать","Select"):saving?t("Сохранить","Save"):t("Открыть","Open"),Submit)))));
        if(directory)name.Visibility=Visibility.Collapsed;
        folder.Text=current;
        dialog.Loaded+=(_,_)=>Browse(current);
        dialog.Closed+=(_,_)=>request++;
        return dialog.ShowDialog()==true?selected:null;
    }

    sealed record Item(string FullPath,bool Folder)
    {
        public string Label=>(Folder?"▸    ":"     ")+Path.GetFileName(FullPath);
    }
}
