using System;
using System.Windows;
using System.Windows.Controls;

// ✉ Komunikace ve velínu (uživatel 15. 12. 2026: „je malá … tlačítko Komunikace může být nad svitkama, stejně po rozkliknutí
// vyběhne modal“): ve sloupci je to velké tlačítko přes celou šířku úplně nahoře. Klik otevře okno zpráv (Messages.cs)
// jako všude jinde. Místo se mění pravým klikem nebo ve velin.txt „komunikace = vlevo | vpravo | pult“.
partial class Abyssa {
    void VelinMessagesDock(StackPanel column) {
        pultMessagesButton.HorizontalAlignment=HorizontalAlignment.Stretch;
        pultMessagesButton.Margin=new Thickness(0,0,0,10);pultMessagesButton.Padding=new Thickness(12,7,12,7);pultMessagesButton.FontSize=15;
        column.Children.Insert(0,pultMessagesButton);
    }
    void VelinMessagesUndock() {
        var column=pultMessagesButton.Parent as Panel;
        if(column!=null) column.Children.Remove(pultMessagesButton);
        pultMessagesButton.HorizontalAlignment=HorizontalAlignment.Left;pultMessagesButton.Margin=new Thickness(12,0,12,6);
        pultMessagesButton.Padding=new Thickness(10,2,10,2);pultMessagesButton.ClearValue(Control.FontSizeProperty);
    }
}
