using NAudio.CoreAudioApi;
using NAudio.Wave;
using System.Windows;
partial class Wolf {
 long nextAudioCheck; string captureId="", captureName="", captureError=""; MMDevice? captureEndpoint;
 void InitSpectrumCapture(){nextAudioCheck=0;PollSpectrumCapture();}
 void StopSpectrumCapture(){var old=capture;capture=null;if(old!=null){try{old.DataAvailable-=Audio;old.Dispose();}catch(Exception ex){Log("audio dispose",ex);}}captureEndpoint?.Dispose();captureEndpoint=null;captureId="";lock(audioGate){audioCount=0;bands=new float[48];level=0;lastAudio=0;}}
 void PollSpectrumCapture(){long now=Environment.TickCount64;if(now<nextAudioCheck)return;nextAudioCheck=now+2000;
 if(!audioNeeded){if(capture!=null)StopSpectrumCapture();return;}
 try{using var en=new MMDeviceEnumerator();using var def=en.GetDefaultAudioEndpoint(DataFlow.Render,Role.Multimedia);string target=def.ID;string name=def.FriendlyName;float peak=0;
 // Prefer the active output if music is routed away from the default endpoint.
 try{peak=def.AudioMeterInformation.MasterPeakValue;foreach(var ep in en.EnumerateAudioEndPoints(DataFlow.Render,DeviceState.Active)){using(ep){float p=ep.AudioMeterInformation.MasterPeakValue;if(p>Math.Max(.015f,peak*1.5f)){target=ep.ID;name=ep.FriendlyName;peak=p;}}}}catch(Exception ex){Log("audio endpoint meter",ex);}
 if(capture==null||captureId!=target){StopSpectrumCapture();captureEndpoint=en.GetDevice(target);var next=new WasapiLoopbackCapture(captureEndpoint);capture=next;captureId=target;captureName=name;captureError="";next.DataAvailable+=Audio;next.RecordingStopped+=(_,e)=>{Dispatcher.BeginInvoke(new Action(()=>{if(!ReferenceEquals(capture,next))return;captureError=e.Exception?.Message??"Cattura interrotta";Log("audio stopped",e.Exception);StopSpectrumCapture();nextAudioCheck=0;}));};next.StartRecording();Log("audio endpoint: "+name+" / "+next.WaveFormat);}
 Send(new{type="audioStatus",endpoint=captureName,signal=now-lastAudio<1000&&level>0.0001,peak,error=captureError});
 }catch(Exception ex){captureError=ex.Message;Log("audio endpoint recovery",ex);StopSpectrumCapture();Send(new{type="audioStatus",endpoint=captureName,signal=false,peak=0,error=captureError});}}
}
