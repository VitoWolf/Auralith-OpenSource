using HidSharp;
using System.Text.Json;
using System.Diagnostics;
partial class Wolf {
 bool novaBusy;
 sealed record NovaState(string model,string pid,int? battery,int? spare,int power,int noise,int transparency,int sidetone,int preset,double[] eq,bool micMuted,int gain);
 static HidDevice[] NovaDevices()=>DeviceList.Local.GetHidDevices(0x1038).Where(d=>new[]{0x12E0,0x12E5,0x225D}.Contains(d.ProductID)&&d.DevicePath.Contains("&mi_04",StringComparison.OrdinalIgnoreCase)).Where(d=>{try{var desc=d.GetReportDescriptor();return desc.OutputReports.Any(x=>x.ReportID==6)&&d.GetMaxOutputReportLength()>=12&&d.GetMaxInputReportLength()>=19;}catch{return false;}}).ToArray();
 sealed class NovaLink:IDisposable {
 readonly HidDevice dev; readonly HidStream stream;
 public NovaLink(HidDevice d){dev=d;if(!d.TryOpen(out var s))throw new InvalidOperationException("Base occupata o accesso negato. Chiudi SteelSeries GG e riprova.");stream=s;stream.ReadTimeout=900;stream.WriteTimeout=1000;}
 public void Dispose()=>stream.Dispose();
 public void Write(byte cmd,params byte[] args){int size=dev.GetMaxOutputReportLength();if(size<args.Length+2||size>1024)throw new InvalidOperationException("Dimensione report non valida");byte[] p=new byte[size];p[0]=6;p[1]=cmd;args.CopyTo(p,2);stream.Write(p,0,p.Length);}
 public byte[] Read(byte cmd,byte report=6){var sw=Stopwatch.StartNew();var p=new byte[dev.GetMaxInputReportLength()];while(sw.ElapsedMilliseconds<1800){int n=stream.Read(p,0,p.Length);if(n>=2&&p[0]==report&&p[1]==cmd)return p.Take(n).ToArray();}throw new TimeoutException("Risposta HID non ricevuta");}
 public byte[] Query(byte cmd){Write(cmd);return Read(cmd);}
 public NovaState State(){var status=Query(0xB0);var settings=Query(0x20);if(status.Length<16||settings.Length<19||status[10]>2||status[8]>10||settings[18]>3||settings.Skip(7).Take(10).Any(x=>x>40))throw new InvalidOperationException("Risposta HID non riconosciuta");int power=status[15];return new NovaState("Arctis Nova Pro Wireless",dev.ProductID.ToString("X4"),power==8&&status[6]<=8?status[6]*100/8:null,status[7]<=8?status[7]*100/8:null,power,status[10],status[8],settings[18],settings[6],settings.Skip(7).Take(10).Select(x=>(x-20)*.5).ToArray(),status[9]!=0,settings[4]);}
 }
 static int NovaValue(JsonElement r,int min,int max){int n=r.GetProperty("value").GetInt32();if(n<min||n>max)throw new InvalidOperationException("Valore non valido");return n;}
 static object NovaWork(JsonElement r){
 var devices=NovaDevices();if(devices.Length==0)throw new InvalidOperationException("Base Nova Pro Wireless non rilevata sull’interfaccia HID supportata.");
 if(devices.Length!=1)throw new InvalidOperationException("Più interfacce Nova compatibili: scollega le altre basi prima di modificare.");
 using var link=new NovaLink(devices[0]);var before=link.State();string action=r.GetProperty("action").GetString()??"read";
 if(action=="read")return new{state=before,message="Stato letto dalla base USB"};
 if(before.power!=8)throw new InvalidOperationException("Accendi la cuffia e collegala alla base prima di modificare.");
 int value=0;double[]? eq=null;
 switch(action){
 case "noise":value=NovaValue(r,0,2);link.Write(0xBD,(byte)value);break;
 case "transparency":value=NovaValue(r,1,10);link.Write(0xB9,(byte)value);break;
 case "sidetone":value=NovaValue(r,0,3);link.Write(0x39,(byte)value);break;
 case "eq":eq=r.GetProperty("values").EnumerateArray().Select(x=>x.GetDouble()).ToArray();if(eq.Length!=10||eq.Any(x=>!double.IsFinite(x)||x< -10||x>10||x*2!=Math.Round(x*2)))throw new InvalidOperationException("EQ non valido");link.Write(0x2E,4);Thread.Sleep(100);link.Write(0x33,eq.Select(x=>(byte)(20+x*2)).ToArray());break;
 case "chatmix":
 value=NovaValue(r,0,100);int game=Math.Min(100,(100-value)*2),chat=Math.Min(100,value*2);
 link.Write(0x45,(byte)game,(byte)chat);
 // This device has no aggregate balance readback. Only a matching live event confirms receipt.
 var evt=link.Read(0x45,7);if(evt.Length<4||evt[2]!=game||evt[3]!=chat)throw new InvalidOperationException("ChatMix non confermato dalla base.");
 return new{state=link.State(),message="Bilanciamento confermato dalla base; routing Game/Chat dipende da Windows/Sonar.",chatmix=value};
 default:throw new InvalidOperationException("Comando non supportato");
 }
 Thread.Sleep(180);var after=link.State();bool ok=action switch{"noise"=>after.noise==value,"transparency"=>after.transparency==value,"sidetone"=>after.sidetone==value,"eq"=>after.preset==4&&after.eq.SequenceEqual(eq!),_=>false};
 if(!ok)throw new InvalidOperationException("Impostazione non confermata: rileggi lo stato reale.");
 link.Write(0x09);return new{state=after,message="Impostazione riletta e confermata; comando salvataggio inviato."};
 }
 async Task NovaBatteryCommand(){if(novaBusy)return;novaBusy=true;try{
 var state=await Task.Run(()=>{var list=NovaDevices();if(list.Length!=1)return null;using var link=new NovaLink(list[0]);var p=link.Query(0xB0);if(p.Length<16)throw new InvalidOperationException("Stato USB incompleto");return new {power=(int)p[15],battery=p[15]==8&&p[6]<=8?(int?)(p[6]*100/8):null,spare=p[7]<=8?(int?)(p[7]*100/8):null};});
 Send(new{type="novaBattery",state});
 }catch(Exception ex){Send(new{type="novaBattery",error=ex.Message});}finally{novaBusy=false;}}
 async Task NovaCommand(JsonElement r){int request=r.GetProperty("request").GetInt32();if(novaBusy){Send(new{type="novaState",request,error="Canale HID occupato"});return;}novaBusy=true;try{var result=await Task.Run(()=>NovaWork(r));Send(new{type="novaState",request,result});}catch(Exception ex){Log("nova HID",ex);Send(new{type="novaState",request,error=ex.Message});}finally{novaBusy=false;}}
}
