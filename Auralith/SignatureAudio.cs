using System.IO;
using System.Text.Json;
using NAudio.CoreAudioApi;
partial class Wolf {
 sealed record SignatureOutputMemory(int Volume,bool Muted);
 sealed class SignatureAudioPrefs {
  public bool PauseOnRemoval{get;set;}
  public Dictionary<string,SignatureOutputMemory> Memories{get;set;}=new();
 }
 sealed record SignatureEndpoint(string Id,string Name,string Format,int Volume,bool Muted);
 SignatureAudioPrefs? signatureAudioPrefs;
 string signaturePreviousEndpoint="";
 long signatureAudioAt;
 bool signatureAudioBusy;
 string SignatureAudioPath=>Path.Combine(dir,"signature-audio.json");
 SignatureAudioPrefs SignatureAudioLoad(){
  if(signatureAudioPrefs!=null)return signatureAudioPrefs;
  var result=new SignatureAudioPrefs();
  try{if(File.Exists(SignatureAudioPath)&&new FileInfo(SignatureAudioPath).Length<=131072){var stored=JsonSerializer.Deserialize<SignatureAudioPrefs>(File.ReadAllText(SignatureAudioPath));if(stored!=null){result.PauseOnRemoval=stored.PauseOnRemoval;foreach(var pair in (stored.Memories??new()).Take(100)){if(pair.Key.Length is >0 and <=1024&&pair.Value!=null&&pair.Value.Volume is >=0 and <=100)result.Memories[pair.Key]=pair.Value;}}}}catch(Exception ex){Log("signature audio preferences",ex);}
  return signatureAudioPrefs=result;
 }
 void SignatureAudioSave(SignatureAudioPrefs value){Directory.CreateDirectory(dir);string tmp=SignatureAudioPath+".tmp";File.WriteAllText(tmp,JsonSerializer.Serialize(value));File.Move(tmp,SignatureAudioPath,true);signatureAudioPrefs=value;}
 static SignatureEndpoint? SignatureReadEndpoint(MMDeviceEnumerator en){
  try{using var d=en.GetDefaultAudioEndpoint(DataFlow.Render,Role.Multimedia);string format="Non disponibile";try{var f=d.AudioClient.MixFormat;format=f.SampleRate+" Hz · "+f.Channels+" ch · "+f.BitsPerSample+" bit";}catch{}return new SignatureEndpoint(d.ID,d.FriendlyName,format,(int)Math.Round(d.AudioEndpointVolume.MasterVolumeLevelScalar*100),d.AudioEndpointVolume.Mute);}catch{return null;}
 }
 static bool SignatureShouldPause(bool enabled,string previous,string current,IEnumerable<string> active)=>enabled&&previous!=""&&previous!=current&&!active.Contains(previous,StringComparer.Ordinal);
 static void VerifySignatureAudioPolicy(){string[] active={"speaker"};if(!SignatureShouldPause(true,"headset","speaker",active)||SignatureShouldPause(false,"headset","speaker",active)||SignatureShouldPause(true,"speaker","speaker",active)||SignatureShouldPause(true,"headset","speaker",new[]{"headset","speaker"})||SignatureShouldPause(true,"","speaker",active))throw new InvalidOperationException("Smart Pause endpoint policy failed");}
 void SignatureAudioTick(){
  var prefs=SignatureAudioLoad();if(!prefs.PauseOnRemoval||signatureAudioBusy||Environment.TickCount64-signatureAudioAt<2500)return;signatureAudioAt=Environment.TickCount64;signatureAudioBusy=true;_=SignatureObserveOutput();
 }
 async Task SignatureObserveOutput(){
  try{
   var result=await Task.Run(()=>{using var en=new MMDeviceEnumerator();var endpoint=SignatureReadEndpoint(en);var ids=new List<string>();foreach(var d in en.EnumerateAudioEndPoints(DataFlow.Render,DeviceState.Active)){using(d)ids.Add(d.ID);}return (endpoint,ids);});
   if(!ready||!SignatureAudioLoad().PauseOnRemoval)return;
   string current=result.endpoint?.Id??"";
   if(SignatureShouldPause(true,signaturePreviousEndpoint,current,result.ids)){
    if(localOut?.PlaybackState==NAudio.Wave.PlaybackState.Playing){FusionToggle();Notice("Smart Pause: uscita audio scollegata");}
    else if(openTuneActive&&playing){OpenTuneWrite("playPause");Notice("Smart Pause: uscita audio scollegata");}
   }
   signaturePreviousEndpoint=current;
  }catch(Exception ex){Log("signature output observation",ex);}finally{signatureAudioBusy=false;}
 }
 async Task SignatureAudioCommand(JsonElement r){
  if(signatureAudioBusy){Send(new{type="signatureAudioState",error="Audio occupato. Riprova."});return;}signatureAudioBusy=true;
  try{
   string action=FS(r,"action");var prefs=SignatureAudioLoad();var next=new SignatureAudioPrefs{PauseOnRemoval=prefs.PauseOnRemoval,Memories=new(prefs.Memories)};
   if(action=="pauseOnRemoval"){next.PauseOnRemoval=FF(r,"value");SignatureAudioSave(next);prefs=next;signaturePreviousEndpoint="";}
   var endpoint=await Task.Run(()=>{using var en=new MMDeviceEnumerator();return SignatureReadEndpoint(en);});
   string message="";
   if(action=="save"){
    if(endpoint==null)throw new InvalidOperationException("Nessuna uscita disponibile");
    if(next.Memories.Count>=100&&!next.Memories.ContainsKey(endpoint.Id))throw new InvalidOperationException("Limite profili raggiunto");
    next.Memories[endpoint.Id]=new SignatureOutputMemory(endpoint.Volume,endpoint.Muted);SignatureAudioSave(next);prefs=next;message="Volume e mute salvati";
   }else if(action=="restore"){
    if(endpoint==null||!prefs.Memories.TryGetValue(endpoint.Id,out var saved))throw new InvalidOperationException("Nessun profilo salvato per questa uscita");
    if(System.Windows.MessageBox.Show("Applicare volume "+saved.Volume+"% e mute "+(saved.Muted?"attivo":"disattivo")+" all'uscita corrente?","Auralith Signature",System.Windows.MessageBoxButton.YesNo)!=System.Windows.MessageBoxResult.Yes)return;
    var expected=endpoint.Id;
    endpoint=await Task.Run(()=>{using var en=new MMDeviceEnumerator();using var d=en.GetDefaultAudioEndpoint(DataFlow.Render,Role.Multimedia);if(d.ID!=expected)throw new InvalidOperationException("Uscita cambiata: ripristino annullato");float old=d.AudioEndpointVolume.MasterVolumeLevelScalar;bool muted=d.AudioEndpointVolume.Mute;try{if(saved.Muted)d.AudioEndpointVolume.Mute=true;d.AudioEndpointVolume.MasterVolumeLevelScalar=saved.Volume/100f;if(!saved.Muted)d.AudioEndpointVolume.Mute=false;}catch{try{d.AudioEndpointVolume.MasterVolumeLevelScalar=old;d.AudioEndpointVolume.Mute=muted;}catch{}throw;}return SignatureReadEndpoint(en);});
    message="Impostazioni applicate; volume riletto da Windows";
   }else if(action=="forget"){
    if(endpoint!=null){next.Memories.Remove(endpoint.Id);SignatureAudioSave(next);prefs=next;message="Profilo rimosso";}
   }else if(action=="diagnostics"){
    var dlg=new Microsoft.Win32.SaveFileDialog{FileName="Auralith-audio-diagnostics.json",Filter="Report JSON (*.json)|*.json",DefaultExt=".json"};
    if(dlg.ShowDialog(this)==true){var report=new{format="auralith-audio-diagnostics-v1",version=BuildVersion,os=Environment.OSVersion.Version.ToString(),provider=openTuneActive?"OpenTune":localTrack!=null?"Local":"External/idle",endpoint=endpoint==null?null:new{endpoint.Name,endpoint.Format,endpoint.Volume,endpoint.Muted},pauseOnRemoval=prefs.PauseOnRemoval,note="Windows shared mix format, not a measured DAC format or acoustic sound level"};File.WriteAllText(dlg.FileName,JsonSerializer.Serialize(report,new JsonSerializerOptions{WriteIndented=true}));message="Report esportato";}
   }else if(action!="read"&&action!="pauseOnRemoval")throw new InvalidOperationException("Comando audio non valido");
   var memory=endpoint!=null?prefs.Memories.GetValueOrDefault(endpoint.Id):null;
   Send(new{type="signatureAudioState",pauseOnRemoval=prefs.PauseOnRemoval,endpoint=endpoint==null?null:new{name=endpoint.Name,format=endpoint.Format,volume=endpoint.Volume,muted=endpoint.Muted},memory=memory==null?null:new{volume=memory.Volume,muted=memory.Muted},message});
  }catch(Exception ex){Send(new{type="signatureAudioState",error=ex.Message});}
  finally{signatureAudioBusy=false;}
 }
}