using System.Diagnostics;
using Windows.Media;
using Windows.Media.Playback;
using Windows.Media.Control;

partial class Wolf {
 MediaPlayer? internalMediaPlayer;
 SystemMediaTransportControls? internalMedia;
 string internalMediaKey="";
 bool? internalDesiredPlaying;
 long internalDesiredUntil;
 bool internalMediaFailed;
 bool IsInternalMediaSession(GlobalSystemMediaTransportControlsSession? value){
  if(value==null)return false;
  string id=value.SourceAppUserModelId??"";
  return id.Equals("AuralithSignaturePreview",StringComparison.OrdinalIgnoreCase)||id.EndsWith("AuralithSignaturePreview.exe",StringComparison.OrdinalIgnoreCase)||id.Equals("AuralithFull",StringComparison.OrdinalIgnoreCase)||id.EndsWith("AuralithFull.exe",StringComparison.OrdinalIgnoreCase)||id.Equals(Environment.ProcessPath,StringComparison.OrdinalIgnoreCase);
 }
 void InitInternalMedia(){
  if(internalMedia!=null||internalMediaFailed)return;
  try{
   internalMediaPlayer=new MediaPlayer();
   internalMediaPlayer.CommandManager.IsEnabled=false;
   internalMedia=internalMediaPlayer.SystemMediaTransportControls;
   internalMedia.IsPlayEnabled=true;internalMedia.IsPauseEnabled=true;internalMedia.IsNextEnabled=true;internalMedia.IsPreviousEnabled=true;internalMedia.IsStopEnabled=true;
   internalMedia.ButtonPressed+=InternalMediaButton;
  }catch(Exception ex){internalMediaFailed=true;Log("Windows media controls",ex);DisposeInternalMedia();}
 }
 void PublishInternalMedia(string title,string artist,string album,bool active){
  InitInternalMedia();if(internalMedia==null)return;
  try{
   if(internalDesiredPlaying==active||Environment.TickCount64>=internalDesiredUntil)internalDesiredPlaying=null;
   string next=title+"|"+artist+"|"+album;
   if(next!=internalMediaKey){var updater=internalMedia.DisplayUpdater;updater.Type=MediaPlaybackType.Music;updater.MusicProperties.Title=title;updater.MusicProperties.Artist=artist;updater.MusicProperties.AlbumTitle=album;updater.Update();internalMediaKey=next;}
   var status=active?MediaPlaybackStatus.Playing:MediaPlaybackStatus.Paused;
   if(internalMedia.PlaybackStatus!=status)internalMedia.PlaybackStatus=status;
   if(!internalMedia.IsEnabled)internalMedia.IsEnabled=true;
  }catch(Exception ex){Log("publish Windows media controls",ex);}
 }
 void SetInternalMediaPlaying(bool desired){
  if(!openTuneActive&&localTrack==null)return;
  if(internalDesiredPlaying==desired&&Environment.TickCount64<internalDesiredUntil)return;
  if(playing==desired)return;
  if(openTuneActive)OpenTuneWrite("playPause");else FusionToggle();
  internalDesiredPlaying=desired;internalDesiredUntil=Environment.TickCount64+2000;
 }
 void InternalMediaButton(SystemMediaTransportControls sender,SystemMediaTransportControlsButtonPressedEventArgs args){
  var button=args.Button;
  Dispatcher.BeginInvoke(new Action(async()=>{
   if(!openTuneActive&&localTrack==null)return;
   try{switch(button){
    case SystemMediaTransportControlsButton.Play:SetInternalMediaPlaying(true);break;
    case SystemMediaTransportControlsButton.Pause:SetInternalMediaPlaying(false);break;
    case SystemMediaTransportControlsButton.Next:if(openTuneActive)OpenTuneWrite("next");else await FusionNext(false);break;
    case SystemMediaTransportControlsButton.Previous:if(openTuneActive)OpenTuneWrite("previous");else await FusionPrevious();break;
    case SystemMediaTransportControlsButton.Stop:if(openTuneActive)OpenTuneStopPlayback();else FusionStop();break;
   }}catch(Exception ex){Log("media button",ex);}
  }));
 }
 void DisableInternalMedia(){
  if(internalMedia==null)return;
  try{if(internalMedia.IsEnabled){internalMedia.PlaybackStatus=MediaPlaybackStatus.Closed;internalMedia.IsEnabled=false;}internalMediaKey="";internalDesiredPlaying=null;}catch(Exception ex){Log("disable media controls",ex);}
 }
 void DisposeInternalMedia(){
  DisableInternalMedia();
  try{if(internalMedia!=null)internalMedia.ButtonPressed-=InternalMediaButton;internalMediaPlayer?.Dispose();}catch(Exception ex){Log("dispose media controls",ex);}
  internalMedia=null;internalMediaPlayer=null;
 }
}
