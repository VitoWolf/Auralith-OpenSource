using NAudio.CoreAudioApi;
using System.Text.Json;
partial class Wolf {
 bool audioDevicesBusy;
 sealed record AudioDeviceRow(string id,string name,string flow,bool active,int volume,bool muted,string format,bool steelseries);
 static object ReadAudioDevices(JsonElement r){
 using var en=new MMDeviceEnumerator();
 string action=r.TryGetProperty("action",out var a)?a.GetString()??"read":"read";
 if(action!="read"){
 string id=r.GetProperty("id").GetString()??"";
 using var dev=en.GetDevice(id);
 if(dev.State!=DeviceState.Active)throw new InvalidOperationException("Dispositivo non attivo");
 if(action=="volume")dev.AudioEndpointVolume.MasterVolumeLevelScalar=(float)Math.Clamp(r.GetProperty("value").GetDouble(),0,100)/100;
 else if(action=="default"){if(!en.EnumerateAudioEndPoints(DataFlow.Render,DeviceState.Active).Any(x=>{using(x)return x.ID==id;}))throw new InvalidOperationException("Uscita audio non valida");SetDefaultRender(id);using var confirmed=en.GetDefaultAudioEndpoint(DataFlow.Render,Role.Multimedia);if(confirmed.ID!=id)throw new InvalidOperationException("Windows non ha confermato il cambio");}
 else if(action=="mute")dev.AudioEndpointVolume.Mute=r.GetProperty("value").GetBoolean();
 else throw new InvalidOperationException("Comando audio non supportato");
 }
 var rows=new List<AudioDeviceRow>();
 foreach(var flow in new[]{DataFlow.Render,DataFlow.Capture}){
 string current="";try{using var d=en.GetDefaultAudioEndpoint(flow,Role.Multimedia);current=d.ID;}catch{}
 foreach(var dev in en.EnumerateAudioEndPoints(flow,DeviceState.Active)){using(dev){try{
 var name=dev.FriendlyName;string format="";try{var f=dev.AudioClient.MixFormat;format=f.SampleRate+" Hz · "+f.Channels+" ch · "+f.BitsPerSample+" bit";}catch{}
 rows.Add(new AudioDeviceRow(dev.ID,name,flow==DataFlow.Render?"output":"input",dev.ID==current,(int)Math.Round(dev.AudioEndpointVolume.MasterVolumeLevelScalar*100),dev.AudioEndpointVolume.Mute,format,System.Text.RegularExpressions.Regex.IsMatch(name,"arctis|steelseries|sonar",System.Text.RegularExpressions.RegexOptions.IgnoreCase)));
 }catch{}}}
 }
 return rows;
 }
 async Task AudioDevicesCommand(JsonElement r){
 int request=r.TryGetProperty("request",out var token)?token.GetInt32():0;if(audioDevicesBusy){Send(new{type="audioDevices",request,error="Audio occupato. Riprova."});return;}audioDevicesBusy=true;
 try{var items=await Task.Run(()=>ReadAudioDevices(r));Send(new{type="audioDevices",request,items});}
 catch(Exception ex){Send(new{type="audioDevices",request,error=ex.Message});}
 finally{audioDevicesBusy=false;}
 }
}
