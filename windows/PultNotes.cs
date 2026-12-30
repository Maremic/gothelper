using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;

// Poznámky k řádkům změn (quest:306): v okně „Změny“ klikneš na řádek, napíšeš poznámku, Enter. Tak projdeš celý diff
// a všechny poznámky pak vložíš do odpovědi session najednou, jako jednu zprávu. Dřív šel do odpovědi jen jeden řádek
// a okno se po něm zavřelo, takže deset připomínek znamenalo desetkrát otevřít změny.
//  • Nic se neposílá odsud: zpráva se vloží do rozepsané odpovědi v pultu, odešleš ji tam jako vždycky.
//  • Poznámky patří session (klíč), ne oknu: přežijí Obnovit, zavření okna i přepnutí na jinou session. Restart Abyssy ne.
//  • Poznámka si drží řádek tak, jak jsi ho viděl; když ho session mezitím přepíše, v seznamu zůstane, jen není vidět v diffu.
partial class Abyssa {
    sealed class DiffNote {
        public string File="",Line="",Quote="",Text="";   // File = ReviewPath, Line = řádek diffu, Quote = odkaz z ReviewLine
    }

    readonly Dictionary<string,List<DiffNote>> diffNotes=new Dictionary<string,List<DiffNote>>();
    DiffNote noteTarget;      // řádek, na který se naposledy kliklo; Text se doplní až při přidání
    TextBox noteInput;
    TextBlock noteWhere;
    StackPanel noteList;
    Button noteSend,noteCopy;
    ScrollViewer noteScroll;

    List<DiffNote> NotesOf(string key) {
        List<DiffNote> notes;
        if(key==null) return new List<DiffNote>();
        if(!diffNotes.TryGetValue(key,out notes)) diffNotes[key]=notes=new List<DiffNote>();
        return notes;
    }

    static string QuoteWhere(string quote) { return quote.Split('\r')[0].Replace("Revize · ",""); }

    // Jedna zpráva pro session: číslované poznámky, u každé místo, řádek a text.
    static string NotesMessage(IList<DiffNote> notes) {
        var text=new StringBuilder("Poznámky k tvým změnám ("+notes.Count+"). Projdi je všechny a ke každé napiš, co jsi s ní udělal.\r\n");
        for(int i=0;i<notes.Count;i++)
            text.Append("\r\n"+(i+1)+". "+notes[i].Quote.Replace("Revize · ","")+notes[i].Text+"\r\n");
        return text.ToString();
    }

    // Poznámky k jednomu řádku diffu. Porovnání textu řádku napřed: ReviewLine počítá čísla řádků od začátku souboru.
    IEnumerable<DiffNote> NotesAt(ChangedFile file,int index) {
        string path=ReviewPath(file),line=file.Diff[index];
        var same=NotesOf(changesKey).Where(n => n.File==path && n.Line==line).ToList();
        if(same.Count==0) return same;
        string quote=ReviewLine(file,index);
        return same.Where(n => n.Quote==quote);
    }

    UIElement BuildNotes() {
        var panel=new DockPanel { Margin=new Thickness(0,8,0,0) };
        noteWhere=new TextBlock { Foreground=Tone("pult-tlumene"),TextTrimming=TextTrimming.CharacterEllipsis,Margin=new Thickness(0,0,0,4) };
        DockPanel.SetDock(noteWhere,Dock.Top);panel.Children.Add(noteWhere);
        var line=new DockPanel();
        var add=ChangesButton(T("Přidat poznámku"),T("Enter v poli udělá totéž, Shift+Enter je nový řádek. Nic neodešle."));
        add.Click+=delegate { AddNote(); };
        DockPanel.SetDock(add,Dock.Right);line.Children.Add(add);
        noteInput=new TextBox { TextWrapping=TextWrapping.Wrap,AcceptsReturn=true,MaxHeight=90,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,
            Padding=new Thickness(4,3,4,3),FontSize=13,Background=PultCard,Foreground=System.Windows.Media.Brushes.Ivory,
            CaretBrush=System.Windows.Media.Brushes.Ivory,BorderBrush=PultRim };
        noteInput.PreviewKeyDown+=(sender,e) => {
            if(e.Key!=Key.Enter || (Keyboard.Modifiers&ModifierKeys.Shift)!=0) return;
            e.Handled=true;AddNote();
        };
        line.Children.Add(noteInput);
        DockPanel.SetDock(line,Dock.Top);panel.Children.Add(line);
        var actions=new DockPanel { Margin=new Thickness(0,6,0,0) };
        noteCopy=ChangesButton(T("Kopírovat poznámky"),T("Zkopíruje všechny poznámky jako jednu zprávu."));
        noteCopy.Click+=delegate { UseNotes(true); };
        noteSend=ChangesButton("",T("Vloží všechny poznámky do odpovědi této session jako jednu zprávu. Odešleš ji až v pultu."));
        noteSend.Click+=delegate { UseNotes(false); };
        var buttons=new StackPanel { VerticalAlignment=VerticalAlignment.Top };
        noteSend.Margin=new Thickness(6,0,0,4);
        buttons.Children.Add(noteSend);buttons.Children.Add(noteCopy);
        DockPanel.SetDock(buttons,Dock.Right);actions.Children.Add(buttons);
        noteList=new StackPanel();
        noteScroll=new ScrollViewer { Content=noteList,MaxHeight=130,VerticalScrollBarVisibility=ScrollBarVisibility.Auto };
        actions.Children.Add(noteScroll);
        panel.Children.Add(actions);
        changesDiff.SelectionChanged+=delegate { PickNoteLine(); };
        ShowNotes();
        return panel;
    }

    // Kurzor v diffu určuje řádek. Klik do pole poznámky ho nezruší, vybraný řádek si pamatujeme.
    void PickNoteLine() {
        var item=changesList.SelectedItem as ListBoxItem;
        var run=DiffRunAtCaret();
        if(item==null || run==null) return;
        var file=(ChangedFile)item.Tag;
        string quote=ReviewLine(file,(int)run.Tag);
        noteTarget=quote==null?null:new DiffNote { File=ReviewPath(file),Line=file.Diff[(int)run.Tag],Quote=quote };
        ShowNoteTarget();
    }

    void ShowNoteTarget() {
        if(noteWhere==null) return;
        noteWhere.Text=noteTarget==null?T("Poznámka: klikni na řádek v rozdílu."):T("Poznámka k: {0}",QuoteWhere(noteTarget.Quote));
    }

    void AddNote() {
        string text=noteInput.Text.Trim();
        if(noteTarget==null) { changesStatus.Text=T("Klikni přímo do textu řádku v rozdílu.");return; }
        if(text.Length==0) { changesStatus.Text=T("Napiš poznámku k vybranému řádku.");noteInput.Focus();return; }
        NotesOf(changesKey).Add(new DiffNote { File=noteTarget.File,Line=noteTarget.Line,Quote=noteTarget.Quote,Text=text });
        noteInput.Clear();
        NotesChanged();
        noteScroll.ScrollToEnd();
    }

    // Diff se překreslí na stejném místě (poznámka je vidět pod řádkem) a vybraný řádek zůstane.
    void NotesChanged() {
        var target=noteTarget;
        var item=changesList.SelectedItem as ListBoxItem;
        double down=changesDiff.VerticalOffset,right=changesDiff.HorizontalOffset;
        ShowDiff(item==null?null:(ChangedFile)item.Tag);
        changesDiff.UpdateLayout();
        changesDiff.ScrollToVerticalOffset(down);changesDiff.ScrollToHorizontalOffset(right);
        noteTarget=target;
        ShowNotes();
    }

    void ShowNotes() {
        if(noteList==null) return;
        ShowNoteTarget();
        var notes=NotesOf(changesKey);
        noteList.Children.Clear();
        foreach(var n in notes) {
            var note=n;
            var row=new DockPanel { Margin=new Thickness(0,1,0,1) };
            var drop=ChangesButton("×",T("Smazat poznámku"));
            drop.Padding=new Thickness(6,0,6,0);
            drop.Click+=delegate { NotesOf(changesKey).Remove(note);NotesChanged(); };
            DockPanel.SetDock(drop,Dock.Right);row.Children.Add(drop);
            var text=new TextBlock { TextTrimming=TextTrimming.CharacterEllipsis,Foreground=System.Windows.Media.Brushes.Ivory,Cursor=Cursors.Hand,
                VerticalAlignment=VerticalAlignment.Center,ToolTip=note.Quote+note.Text };
            text.Inlines.Add(new Run(QuoteWhere(note.Quote).Split(new[]{" · "},2,StringSplitOptions.None).Last()+"  ") { Foreground=Tone("pult-tlumene") });
            text.Inlines.Add(new Run(note.Text.Replace("\r\n"," ")));
            // Klik na poznámku ukáže soubor, ke kterému patří.
            text.MouseLeftButtonUp+=delegate {
                foreach(ListBoxItem item in changesList.Items) if(ReviewPath((ChangedFile)item.Tag)==note.File) { changesList.SelectedItem=item;changesList.ScrollIntoView(item);return; }
                changesStatus.Text=T("Soubor téhle poznámky už mezi změnami není.");
            };
            row.Children.Add(text);
            noteList.Children.Add(row);
        }
        noteSend.Content=T("Vložit do odpovědi ({0})",notes.Count);
        noteSend.Visibility=notes.Count>0?changesReply.Visibility:Visibility.Collapsed;
        noteCopy.Visibility=notes.Count>0?Visibility.Visible:Visibility.Collapsed;
    }

    // Po vložení do odpovědi se seznam vyprázdní (text už je v pultu). Kopírování ho nechá, schránka se snadno přepíše.
    void UseNotes(bool copy) {
        var notes=NotesOf(changesKey);
        if(notes.Count==0) return;
        string message=NotesMessage(notes);
        if(copy) {
            try { Clipboard.SetText(message);changesStatus.Text=T("Poznámky jsou ve schránce."); }
            catch(System.Runtime.InteropServices.ExternalException) { changesStatus.Text=T("Schránka je obsazená. Zkus to znovu."); }
            return;
        }
        string why;
        var input=ReplyInput(out why);
        if(input==null) { changesStatus.Text=why.Length>0?why:T("Odpověď této session není dostupná. Použij Kopírovat poznámky.");return; }
        notes.Clear();NotesChanged();
        PutInReply(input,message);
    }
}
