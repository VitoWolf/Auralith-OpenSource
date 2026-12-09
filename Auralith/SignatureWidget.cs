using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
partial class Wolf {
 Window? signatureWidget;
 TextBlock? signatureWidgetTitle,signatureWidgetArtist,signatureWidgetPosition;
 Button? signatureWidgetPlay;
 ProgressBar? signatureWidgetProgress;
 string signatureWidgetLastTitle="",signatureWidgetLastArtist="";
 double signatureWidgetLastPosition,signatureWidgetLastDuration;
 bool signatureWidgetLastPlaying,signatureWidgetBusy;
 void SignatureToggleWidget(){
  if(signatureWidget!=null){SignatureCloseWidget();return;}
  if(sessionLocked)return;
  var w=new Window{Title="Auralith Mini",Width=330,Height=186,MinWidth=280,MinHeight=160,ResizeMode=ResizeMode.NoResize,WindowStyle=WindowStyle.ToolWindow,Topmost=true,ShowInTaskbar=false,Background=new SolidColorBrush(Color.FromRgb(22,22,28)),Foreground=Brushes.White,WindowStartupLocation=WindowStartupLocation.Manual};
  var work=SystemParameters.WorkArea;w.Left=Math.Max(work.Left,work.Right-w.Width-18);w.Top=Math.Max(work.Top,work.Bottom-w.Height-18);
  var root=new StackPanel{Margin=new Thickness(15)};
  signatureWidgetTitle=new TextBlock{FontSize=17,FontWeight=FontWeights.SemiBold,TextTrimming=TextTrimming.CharacterEllipsis};
  signatureWidgetArtist=new TextBlock{FontSize=12,Foreground=Brushes.LightGray,TextTrimming=TextTrimming.CharacterEllipsis,Margin=new Thickness(0,3,0,9)};
  signatureWidgetProgress=new ProgressBar{Minimum=0,Maximum=1,Height=4,Foreground=new SolidColorBrush(Color.FromRgb(160,139,220))};
  signatureWidgetPosition=new TextBlock{FontSize=11,Foreground=Brushes.LightGray,Margin=new Thickness(0,4,0,4)};
  var row=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Center};
  Button Make(string text,string tip,Func<Task> action){var b=new Button{Content=text,ToolTip=tip,MinWidth=65,Height=32,Margin=new Thickness(4,0,4,0)};b.Click+=async(_,_)=>{if(signatureWidgetBusy||sessionLocked)return;signatureWidgetBusy=true;try{await action();}catch(Exception ex){Notice("Mini player: "+ex.Message);}finally{signatureWidgetBusy=false;}};return b;}
  row.Children.Add(Make("◀◀","Precedente",async()=>{if(openTuneActive)OpenTuneWrite("previous");else if(localTrack!=null)await FusionPrevious();else if(session!=null)await session.TrySkipPreviousAsync();}));
  signatureWidgetPlay=Make("Play","Riproduci / pausa",async()=>{if(fullAwaiting||fullRestoring)await ResumeFullSession();else if(openTuneActive)OpenTuneWrite("playPause");else if(localTrack!=null)FusionToggle();else if(session!=null)await session.TryTogglePlayPauseAsync();});
  row.Children.Add(signatureWidgetPlay);row.Children.Add(Make("▶▶","Successivo",async()=>{if(openTuneActive)OpenTuneWrite("next");else if(localTrack!=null)await FusionNext(false);else if(session!=null)await session.TrySkipNextAsync();}));
  root.Children.Add(signatureWidgetTitle);root.Children.Add(signatureWidgetArtist);root.Children.Add(signatureWidgetProgress);root.Children.Add(signatureWidgetPosition);root.Children.Add(row);w.Content=root;
  w.Closed+=(_,_)=>{if(signatureWidget==w){signatureWidget=null;signatureWidgetTitle=null;signatureWidgetArtist=null;signatureWidgetPosition=null;signatureWidgetPlay=null;signatureWidgetProgress=null;}};
  signatureWidget=w;SignatureDrawWidget();w.Show();
 }
 void SignatureCloseWidget(){var w=signatureWidget;w?.Close();}
 void SignatureClearWidget(){signatureWidgetLastTitle="";signatureWidgetLastArtist="";signatureWidgetLastPosition=signatureWidgetLastDuration=0;signatureWidgetLastPlaying=false;SignatureDrawWidget();}
 void SignatureWidgetTick(){if(signatureWidget is {} w&&sessionLocked&&w.IsVisible)w.Hide();else if(signatureWidget is {} visible&&!sessionLocked&&!visible.IsVisible)visible.Show();}
 void SignatureWidgetMedia(string json){try{if(signaturePrivate){SignatureClearWidget();return;}using var doc=JsonDocument.Parse(json);var d=doc.RootElement;if(FS(d,"type")!="media")return;signatureWidgetLastTitle=FS(d,"title");signatureWidgetLastArtist=FS(d,"artist");signatureWidgetLastPosition=Math.Max(0,FN(d,"position"));signatureWidgetLastDuration=Math.Max(0,FN(d,"duration"));signatureWidgetLastPlaying=FF(d,"playing");SignatureDrawWidget();}catch{}}
 void SignatureDrawWidget(){if(signatureWidgetTitle==null)return;signatureWidgetTitle.Text=signaturePrivate?"Ascolto privato":string.IsNullOrWhiteSpace(signatureWidgetLastTitle)?"Nessun brano":signatureWidgetLastTitle;signatureWidgetArtist!.Text=signaturePrivate?"Metadati nascosti":signatureWidgetLastArtist;signatureWidgetPlay!.Content=signatureWidgetLastPlaying?"Pausa":"Play";signatureWidgetProgress!.Maximum=Math.Max(1,signatureWidgetLastDuration);signatureWidgetProgress.Value=Math.Clamp(signatureWidgetLastPosition,0,signatureWidgetProgress.Maximum);static string Time(double seconds)=>TimeSpan.FromSeconds(Math.Clamp(seconds,0,86400)).ToString(@"mm\:ss");signatureWidgetPosition!.Text=Time(signatureWidgetLastPosition)+" / "+Time(signatureWidgetLastDuration);}
}
