using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;
partial class Wolf {
 Grid providerRoot = new();
 DockPanel providerPanel = new();
 Grid providerContent = new();
 readonly Dictionary<string,WebView2> providerViews = new();
 string currentProvider = "";
 TextBox providerSearch = new();
 TextBlock providerStatus = new();
 ComboBox providerFilter = new();
 bool providerOpening;
 static SolidColorBrush Ink(byte r,byte g,byte b)=>new(Color.FromRgb(r,g,b));
 void InitProviderHost(){
  providerRoot.Children.Add(web); providerPanel.Background=Ink(15,17,23); providerPanel.Visibility=Visibility.Hidden;
  providerRoot.Children.Add(providerPanel);Content=providerRoot;
  var header=new DockPanel{Background=Ink(22,25,34),LastChildFill=true};DockPanel.SetDock(header,Dock.Top);providerPanel.Children.Add(header);
  Button Btn(string name,Action action){var x=new Button{Content=name,Padding=new Thickness(10,8,10,8),Margin=new Thickness(4),Foreground=Brushes.White,Background=Ink(37,42,55),BorderThickness=new Thickness(0)};x.Click+=(_,_)=>{try{action();}catch(Exception ex){providerStatus.Text=ex.Message;}};return x;}
  var brand=Btn("AURALITH  /  Home",HideProvider);DockPanel.SetDock(brand,Dock.Left);header.Children.Add(brand);
  var right=new StackPanel{Orientation=Orientation.Horizontal};DockPanel.SetDock(right,Dock.Right);header.Children.Add(right);
  right.Children.Add(Btn("—",()=>WindowState=WindowState.Minimized));right.Children.Add(Btn("□",()=>WindowState=WindowState==WindowState.Maximized?WindowState.Normal:WindowState.Maximized));right.Children.Add(Btn("×",()=>Close()));
  var drag=new TextBlock{Text="     MUSIC SPACE",Foreground=Brushes.LightGray,VerticalAlignment=VerticalAlignment.Center};drag.MouseLeftButtonDown+=(_,_)=>BeginNativeDrag();header.Children.Add(drag);
  var toolbar=new WrapPanel{Background=Ink(22,25,34)};DockPanel.SetDock(toolbar,Dock.Top);providerPanel.Children.Add(toolbar);
  foreach(var item in new[]{("spotify","Spotify"),("youtube","YouTube"),("ytmusic","YouTube Music"),("apple","Apple Music")}){var id=item.Item1;toolbar.Children.Add(Btn(item.Item2,()=>_ = OpenProviderWindow(id,ProviderUrl(id,"","all"),false)));}
  toolbar.Children.Add(Btn("←",()=>{if(CurrentView()?.CoreWebView2?.CanGoBack==true)CurrentView()!.CoreWebView2.GoBack();}));toolbar.Children.Add(Btn("→",()=>{if(CurrentView()?.CoreWebView2?.CanGoForward==true)CurrentView()!.CoreWebView2.GoForward();}));toolbar.Children.Add(Btn("↻",()=>CurrentView()?.CoreWebView2?.Reload()));
  var searchbar=new DockPanel{Background=Ink(22,25,34),LastChildFill=true};DockPanel.SetDock(searchbar,Dock.Top);providerPanel.Children.Add(searchbar);
  var searchBtn=Btn("Cerca",SearchProvider);DockPanel.SetDock(searchBtn,Dock.Right);searchbar.Children.Add(searchBtn);
  foreach(var t in new[]{"Tutto","Brano","Artista","Album"})providerFilter.Items.Add(t);providerFilter.SelectedIndex=0;providerFilter.Margin=new Thickness(5);providerFilter.MinWidth=100;DockPanel.SetDock(providerFilter,Dock.Right);searchbar.Children.Add(providerFilter);
  providerSearch.Margin=new Thickness(8,5,5,5);providerSearch.Padding=new Thickness(9);providerSearch.Foreground=Brushes.White;providerSearch.Background=Ink(30,34,44);providerSearch.BorderThickness=new Thickness(0);providerSearch.ToolTip="Titolo, artista, album o link del brano";providerSearch.KeyDown+=(_,e)=>{if(e.Key==System.Windows.Input.Key.Enter)SearchProvider();};searchbar.Children.Add(providerSearch);
  var bottom=new DockPanel{Background=Ink(22,25,34)};DockPanel.SetDock(bottom,Dock.Bottom);providerPanel.Children.Add(bottom);var home=Btn("Torna al player (mantieni sessione)",HideProvider);DockPanel.SetDock(home,Dock.Right);bottom.Children.Add(home);var stop=Btn("Chiudi servizio",CloseProvider);DockPanel.SetDock(stop,Dock.Right);bottom.Children.Add(stop);
  var controls=new StackPanel{Orientation=Orientation.Horizontal};DockPanel.SetDock(controls,Dock.Left);bottom.Children.Add(controls);
  controls.Children.Add(Btn("⏮",()=>_ = ProviderTransport("prev")));controls.Children.Add(Btn("⏯",()=>_ = ProviderTransport("play")));controls.Children.Add(Btn("⏭",()=>_ = ProviderTransport("next")));
  providerStatus.Margin=new Thickness(12);providerStatus.Foreground=Brushes.LightGray;providerStatus.TextWrapping=TextWrapping.Wrap;bottom.Children.Add(providerStatus);
  providerPanel.Children.Add(providerContent);
 }
 async Task ProviderTransport(string action){try{if(session==null){providerStatus.Text="Il servizio non espone ancora una sessione Windows. Usa i suoi controlli.";return;}bool ok=action switch{"prev"=>await session.TrySkipPreviousAsync(),"next"=>await session.TrySkipNextAsync(),_=>await session.TryTogglePlayPauseAsync()};if(!ok)providerStatus.Text="Controllo non disponibile per la sessione Windows corrente.";}catch(Exception ex){providerStatus.Text=ex.Message;}}
 WebView2? CurrentView()=>providerViews.TryGetValue(currentProvider,out var v)?v:null;
 bool TryProviderLink(string text,out string provider,out string url){provider="";url=text.Trim();if(url.StartsWith("spotify:track:",StringComparison.OrdinalIgnoreCase)&&IsMusicLink(url))url="https://open.spotify.com/track/"+url.Split(':')[2];if(!IsMusicLink(url)||!Uri.TryCreate(url,UriKind.Absolute,out var link))return false;provider=link.Host switch{"open.spotify.com"=>"spotify","www.youtube.com"=>"youtube","music.youtube.com"=>"ytmusic","music.apple.com"=>"apple",_=>""};return provider!="";}
 void SearchProvider(){if(currentProvider=="")return;if(TryProviderLink(providerSearch.Text,out var p,out var u)){_=OpenProviderWindow(p,u);return;}string filter=new[]{"all","track","artist","album"}[Math.Clamp(providerFilter.SelectedIndex,0,3)];_=OpenProviderWindow(currentProvider,ProviderUrl(currentProvider,providerSearch.Text,filter));}
 void HideProvider(){providerPanel.Visibility=Visibility.Hidden;web.Visibility=Visibility.Visible;}
 async Task ResumeProvider(){if(currentProvider==""){Notice("Apri prima un servizio musicale.");return;}await OpenProviderWindow(currentProvider,ProviderUrl(currentProvider,"","all"),false);}

 void CloseProvider(){if(providerViews.Remove(currentProvider,out var view)){providerContent.Children.Remove(view);view.Dispose();}HideProvider();currentProvider="";}
 void DisposeProviderHost(){foreach(var v in providerViews.Values)v.Dispose();providerViews.Clear();}
 async Task OpenProviderWindow(string p,string url,bool navigate=true){
  if(providerOpening)return;if(!ProviderNavigation(url))throw new InvalidOperationException("Indirizzo non riconosciuto.");providerOpening=true;
  try{if(localTrack!=null)FusionStop();if(cinema)ExitCinema();if(islandActive)ExitIsland();currentProvider=p;web.Visibility=Visibility.Hidden;providerPanel.Visibility=Visibility.Visible;foreach(var old in providerViews.Keys.Where(k=>k!=p).ToArray()){var stale=providerViews[old];providerViews.Remove(old);providerContent.Children.Remove(stale);stale.Dispose();}
   if(providerViews.TryGetValue(p,out var existing)){existing.Visibility=Visibility.Visible;if(navigate)existing.CoreWebView2?.Navigate(url);providerStatus.Text="Sessione "+p+" · player ufficiale";return;}
   var view=new WebView2{DefaultBackgroundColor=System.Drawing.Color.FromArgb(255,15,17,23)};providerViews[p]=view;providerContent.Children.Add(view);providerStatus.Text="Caricamento del servizio ufficiale…";
   var env=await CoreWebView2Environment.CreateAsync(null,Path.Combine(dir,"Providers",p));if(!providerViews.TryGetValue(p,out var check)||check!=view)return;await view.EnsureCoreWebView2Async(env);if(!providerViews.TryGetValue(p,out check)||check!=view)return;
   var core=view.CoreWebView2;core.Settings.IsWebMessageEnabled=false;core.Settings.AreHostObjectsAllowed=false;core.Settings.AreDevToolsEnabled=false;
   core.NavigationStarting+=(_,n)=>{if(!ProviderNavigation(n.Uri)){n.Cancel=true;providerStatus.Text="Navigazione non consentita: usa le pagine ufficiali del servizio.";}};
   core.NewWindowRequested+=(_,n)=>{n.Handled=true;if(ProviderNavigation(n.Uri))core.Navigate(n.Uri);};
   core.NavigationCompleted+=(_,n)=>{if(currentProvider==p)providerStatus.Text=n.IsSuccess?"Player ufficiale · "+(Uri.TryCreate(core.Source,UriKind.Absolute,out var address)?address.Host:p):"Caricamento non riuscito: "+n.WebErrorStatus;};core.Navigate(url);
  }catch(Exception ex){Log("provider host",ex);if(providerViews.Remove(p,out var bad)){providerContent.Children.Remove(bad);bad.Dispose();}providerStatus.Text="Servizio non disponibile: "+ex.Message;}
  finally{providerOpening=false;}
 }
}
