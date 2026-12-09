using System.Text.Json;
using Windows.Devices.Bluetooth;
using Windows.Devices.Bluetooth.Rfcomm;
using Windows.Networking.Sockets;
using Windows.Storage.Streams;

// Isolated opt-in control channel. Existing BluetoothRecovery and SpectrumRecovery stay unchanged.
partial class Wolf {
 bool headsetBusy,headsetPolling,headsetUserWaiting;
 string headsetMonitorId="";
 long headsetNextPoll,headsetFullPoll,headsetPanelUntil;
 readonly Dictionary<int,int> headsetLastWear=new();
 bool headsetWearEnabled;
 void SelectHeadsetMonitor(string id){if(string.Equals(headsetMonitorId,id,StringComparison.OrdinalIgnoreCase))return;headsetMonitorId=id;headsetLastWear.Clear();headsetWearEnabled=false;headsetNextPoll=0;headsetFullPoll=0;}
 void DiscoverHeadsetMonitor(IEnumerable<BtRow> rows){
  var candidates=rows.Where(x=>x.connected&&Air8(x.name)&&x.id.Length==12&&ulong.TryParse(x.id,System.Globalization.NumberStyles.HexNumber,null,out _)).ToArray();
  if(candidates.Any(x=>x.id.Equals(headsetMonitorId,StringComparison.OrdinalIgnoreCase)))return;
  SelectHeadsetMonitor(candidates.Length==1?candidates[0].id:"");
 }
 static bool HeadsetWorn(int state)=>state is 3 or 7;
 static bool HeadsetRemoved(int state)=>state is 1 or 4 or 5;
 void ObserveHeadsetWear(string id,Dictionary<int,int> wear){
  if(id!=headsetMonitorId)return;
  bool removed=false;
  foreach(var pair in wear.Where(x=>x.Key is 1 or 2)){
   if(headsetLastWear.TryGetValue(pair.Key,out int previous)&&HeadsetWorn(previous)&&HeadsetRemoved(pair.Value))removed=true;
   if(HeadsetWorn(pair.Value)||HeadsetRemoved(pair.Value))headsetLastWear[pair.Key]=pair.Value;
   else headsetLastWear.Remove(pair.Key);
  }
  if(!removed||!headsetWearEnabled||!playing||(!openTuneActive&&localTrack==null))return;
  try{using var en=new NAudio.CoreAudioApi.MMDeviceEnumerator();using var output=en.GetDefaultAudioEndpoint(NAudio.CoreAudioApi.DataFlow.Render,NAudio.CoreAudioApi.Role.Multimedia);
   if(Air8(output.FriendlyName))SetInternalMediaPlaying(false);
  }catch(Exception ex){Log("headset wear pause",ex);}
 }
 void HeadsetMonitorTick(){
  long now=Environment.TickCount64;bool visible=now<headsetPanelUntil;
  if(headsetBusy||headsetUserWaiting||headsetMonitorId==""||now<headsetNextPoll||(!visible&&!(playing&&(openTuneActive||localTrack!=null))))return;
  headsetNextPoll=now+(playing?3000:7000);
  _=PollHeadsetMonitor(headsetMonitorId,visible);
 }
 async Task PollHeadsetMonitor(string id,bool visible){
  headsetBusy=true;headsetPolling=true;
  try{
   if(!ulong.TryParse(id,System.Globalization.NumberStyles.HexNumber,null,out ulong address))return;
   using var dev=await BtWait(BluetoothDevice.FromBluetoothAddressAsync(address),3);
   if(dev==null||dev.ConnectionStatus!=BluetoothConnectionStatus.Connected||!Air8(dev.Name)){if(headsetMonitorId==id)SelectHeadsetMonitor("");return;}
   using var ch=await OpenHeadset(dev);
   var wear=new Dictionary<int,int>();var raw=await ch.Request(0x0109,Array.Empty<byte>());
   if(raw.Length>=2&&raw.Length==2+raw[1]*2)for(int i=2;i<raw.Length;i+=2)if(raw[i] is 1 or 2)wear[raw[i]]=raw[i+1];
   if(headsetMonitorId!=id)return;
   ObserveHeadsetWear(id,wear);
   var update=new Dictionary<string,object>{{"wear",wear}};
   if(Environment.TickCount64>=headsetFullPoll){
    headsetFullPoll=Environment.TickCount64+10000;
    try{var flags=await ch.Request(0x010D,new byte[]{1,4});if(flags.Length==4&&flags[1]==1&&flags[2]==4&&flags[3]<=1){headsetWearEnabled=flags[3]==1;update["wearEnabled"]=headsetWearEnabled;}}catch(Exception ex){Log("headset monitor wear flag",ex);}
    if(visible){
     try{update["mode"]=ReadNoise(await ch.Request(0x010C,new byte[]{1,1}));}catch(Exception ex){Log("headset monitor ANC",ex);}
     try{var eq=await ch.Request(0x010F,Array.Empty<byte>());if(eq.Length==2)update["eq"]=(int)eq[1];}catch(Exception ex){Log("headset monitor EQ",ex);}
     try{var p=await ch.Request(0x0106,Array.Empty<byte>());var batteries=new Dictionary<int,int>();var charging=new Dictionary<int,bool>();if(p.Length>=2&&p.Length==2+p[1]*2)for(int i=2;i<p.Length;i+=2){int n=p[i+1]&127;if(p[i] is >=1 and <=3&&n<=100){batteries[p[i]]=n;charging[p[i]]=(p[i+1]&128)!=0;}}if(batteries.Count>0){update["batteries"]=batteries;update["charging"]=charging;}}catch(Exception ex){Log("headset monitor battery",ex);}
    }
   }
   if(visible&&headsetMonitorId==id)Send(new{type="headsetMonitor",id,update});
  }catch(Exception ex){headsetNextPoll=Environment.TickCount64+15000;Log("headset monitor",ex);}
  finally{headsetPolling=false;headsetBusy=false;}
 }
 static bool Air8(string name)=>System.Text.RegularExpressions.Regex.IsMatch(name,@"\b(?:realme\s+)?buds\s+air\s*8\b",System.Text.RegularExpressions.RegexOptions.IgnoreCase)&&!name.Contains("Pro",StringComparison.OrdinalIgnoreCase);
 static readonly byte[] NoiseModes={0,1,2,4,8,16,32};
 static readonly byte[] FeatureIds={4,5,6,8,9,12,17,24,26,27,29}; // wear, game, dual connection, wind, spatial
 sealed class HeadsetState {
  public List<Gesture> gestures{get;set;}=new(); public List<EqSlot> customEq{get;set;}=new(); public List<DynamicBand> dynamicAudio{get;set;}=new(); public string firmware{get;set;}=""; public int? mode{get;set;} public int? eq{get;set;} public bool anc{get;set;}
  public Dictionary<int,int> batteries{get;set;}=new(); public Dictionary<int,bool> features{get;set;}=new();
  public Dictionary<int,int> wear{get;set;}=new(); public Dictionary<int,bool> charging{get;set;}=new(); public string warning{get;set;}="";
 }
 sealed class TlChannel:IDisposable {
  readonly StreamSocket socket; readonly DataReader reader; readonly DataWriter writer; byte seq;
  public TlChannel(StreamSocket s){socket=s;reader=new DataReader(s.InputStream);writer=new DataWriter(s.OutputStream);}
  public void Dispose(){try{reader.Dispose();}finally{try{writer.Dispose();}finally{socket.Dispose();}}}
  async Task<byte[]> Read(int n,CancellationToken ct){if(n==0)return Array.Empty<byte>();uint got=await reader.LoadAsync((uint)n).AsTask(ct);if(got!=(uint)n)throw new System.IO.EndOfStreamException("Canale cuffia chiuso");var data=new byte[n];reader.ReadBytes(data);return data;}
  public async Task<byte[]> Request(ushort cmd,byte[] payload){using var ct=new CancellationTokenSource(TimeSpan.FromSeconds(4));int len=7+payload.Length;var frame=new List<byte>{0xAA};int v=len;while(v>=128){frame.Add((byte)((v&127)|128));v>>=7;}frame.Add((byte)v);if(++seq==255)seq=1;frame.AddRange(new byte[]{0,0,(byte)cmd,(byte)(cmd>>8),seq,(byte)payload.Length,(byte)(payload.Length>>8)});frame.AddRange(payload);writer.WriteBytes(frame.ToArray());await writer.StoreAsync().AsTask(ct.Token);
   for(int i=0;i<64;i++){if((await Read(1,ct.Token))[0]!=0xAA)continue;int size=0;bool end=false;for(int shift=0;shift<21;shift+=7){int b=(await Read(1,ct.Token))[0];size|=(b&127)<<shift;if((b&128)==0){end=true;break;}}if(!end||size<7||size>8192)throw new InvalidOperationException("Frame Bluetooth non valido");byte[] p=await Read(size,ct.Token);int count=p[5]|p[6]<<8;if(count!=size-7||p[0]!=0||p[1]!=0)throw new InvalidOperationException("Payload Bluetooth non valido");if((p[2]|p[3]<<8)!=(cmd|0x8000)||p[4]!=seq)continue;var result=p.Skip(7).ToArray();if(result.Length==0||result[0]!=0)throw new InvalidOperationException("Comando rifiutato dalla cuffia: "+cmd.ToString("X4"));return result;}
   throw new InvalidOperationException("Risposta della cuffia non ricevuta");
  }
 }
 static async Task<TlChannel> OpenHeadset(BluetoothDevice dev){var uuids=new[]{"00001101-0000-1000-8000-00805F9B34FB","0000079A-D102-11E1-9B23-00025B00A5A5","00001107-D102-11E1-9B23-00025B00A5A5"};Exception? last=null;
  foreach(string uuid in uuids){try{var result=await BtWait(dev.GetRfcommServicesForIdAsync(RfcommServiceId.FromUuid(new Guid(uuid)),BluetoothCacheMode.Cached),3);try{foreach(var svc in result.Services){var socket=new StreamSocket();try{using var timeout=new CancellationTokenSource(TimeSpan.FromSeconds(5));await socket.ConnectAsync(svc.ConnectionHostName,svc.ConnectionServiceName,SocketProtectionLevel.BluetoothEncryptionAllowNullAuthentication).AsTask(timeout.Token);return new TlChannel(socket);}catch(Exception ex){last=ex;socket.Dispose();}}}finally{foreach(var svc in result.Services)svc.Dispose();}}catch(Exception ex){last=ex;}}
  throw new InvalidOperationException("Canale di controllo non disponibile. Chiudi realme Link e riprova. "+last?.Message);
 }
 static int ReadNoise(byte[] p){if(p.Length<4||p[1]!=1||p[2]!=1)throw new InvalidOperationException("Risposta ANC non riconosciuta");int value=p[3]|(p.Length>4?p[4]<<8:0);if(!NoiseModes.Contains((byte)value)||value>255)throw new InvalidOperationException("Modalità ANC non riconosciuta: "+value);return value==1?0:value;}
 async Task<HeadsetState> ReadHeadset(TlChannel ch,byte[] caps){var s=new HeadsetState();bool Supports(int bit)=>caps.Length>1+bit/8&&(caps[1+bit/8]&(1<<(bit%8)))!=0;
  try{s.mode=ReadNoise(await ch.Request(0x010C,new byte[]{1,1}));s.anc=true;}catch(Exception ex){s.warning="ANC: "+ex.Message;}
  try{var p=await ch.Request(0x0106,Array.Empty<byte>());if(p.Length>=2&&p.Length==2+p[1]*2)for(int i=2;i<p.Length;i+=2){int id=p[i],n=p[i+1]&127;if(id>=1&&id<=3&&n>=0&&n<=100){s.batteries[id]=n;s.charging[id]=(p[i+1]&128)!=0;}}}catch(Exception ex){s.warning+=(s.warning==""?"":" · ")+"Batteria: "+ex.Message;}
  // Feature flags are exposed only if the device returns the exact requested ID and boolean state.
  try{var p=await ch.Request(0x010D,new byte[]{(byte)FeatureIds.Length}.Concat(FeatureIds).ToArray());if(p.Length>=2&&p.Length==2+p[1]*2)for(int i=2;i<p.Length;i+=2)if(FeatureIds.Contains(p[i])&&p[i+1]<=1)s.features[p[i]]=p[i+1]==1;}catch(Exception ex){s.warning+=(s.warning==""?"":" · ")+"Funzioni: "+ex.Message;}
  try{var p=await ch.Request(0x010F,Array.Empty<byte>());if(p.Length==2)s.eq=p[1];}catch(Exception ex){s.warning+=(s.warning==""?"":" · ")+"EQ: "+ex.Message;}
  try{var p=await ch.Request(0x0109,Array.Empty<byte>());if(p.Length>=2&&p.Length==2+p[1]*2)for(int i=2;i<p.Length;i+=2)if(p[i]>=1&&p[i]<=3)s.wear[p[i]]=p[i+1];}catch(Exception ex){s.warning+=(s.warning==""?"":" · ")+"Stato auricolari: "+ex.Message;}
  await ReadHeadsetPro(ch,s);
  return s;
 }
 async Task HeadsetCommand(JsonElement r){string id=r.GetProperty("id").GetString()??"",action=r.GetProperty("action").GetString()??"";string request=r.GetProperty("request").GetString()??"";if(headsetBusy&&headsetPolling){headsetUserWaiting=true;try{for(int i=0;i<100&&headsetPolling;i++)await Task.Delay(150);}finally{headsetUserWaiting=false;}}if(headsetBusy){Send(new{type="headsetState",id,request,error="Operazione già in corso. Riprova."});return;}headsetBusy=true;try{
  if(id.Length!=12||!ulong.TryParse(id,System.Globalization.NumberStyles.HexNumber,null,out ulong address))throw new InvalidOperationException("Indirizzo Bluetooth non valido");
  var rows=await Task.Run(ClassicNative);var row=rows.FirstOrDefault(x=>x.id.Equals(id,StringComparison.OrdinalIgnoreCase)&&x.connected);if(row==null||!Air8(row.name))throw new InvalidOperationException("Profilo di controllo non disponibile per questo modello o cuffia disconnessa.");
  using var dev=await BtWait(BluetoothDevice.FromBluetoothAddressAsync(address));if(dev==null||dev.ConnectionStatus!=BluetoothConnectionStatus.Connected||!Air8(dev.Name))throw new InvalidOperationException("Cuffia non connessa o modello non riconosciuto.");
  using var ch=await OpenHeadset(dev);await Task.Delay(300);try{await ch.Request(0x0101,new byte[]{2,0});}catch(Exception ex){Log("headset device info",ex);}var s=await ReadHeadset(ch,Array.Empty<byte>());string message="Stato letto dalla cuffia";
  if(action=="noise"){int value=r.GetProperty("value").GetInt32();if(!s.anc||!NoiseModes.Contains((byte)value)||value>255||value<0)throw new InvalidOperationException("Modalità non disponibile");await ch.Request(0x0404,new byte[]{1,1,(byte)value});await Task.Delay(250);s.mode=ReadNoise(await ch.Request(0x010C,new byte[]{1,1}));if(s.mode!=(value==1?0:value))throw new InvalidOperationException("La cuffia non ha confermato la modalità richiesta. Rileggi lo stato.");message="Modalità confermata dalla cuffia";}
  else if(action=="eq"){int value=r.GetProperty("value").GetInt32();if(s.eq==null||value<0||(value>3&&!s.customEq.Any(x=>x.id==value&&x.bands.Count>0)))throw new InvalidOperationException("Preset non disponibile");await ch.Request(0x0406,new byte[]{(byte)value});await Task.Delay(250);var p=await ch.Request(0x010F,Array.Empty<byte>());if(p.Length!=2||p[1]!=value)throw new InvalidOperationException("La cuffia non ha confermato il preset.");s.eq=value;message="Preset confermato dalla cuffia";}
  else if(action=="feature"){int f=r.GetProperty("feature").GetInt32();bool value=r.GetProperty("value").GetBoolean();if(!s.features.ContainsKey(f))throw new InvalidOperationException("Funzione non dichiarata dalla cuffia");await ch.Request(0x0403,new byte[]{(byte)f,(byte)(value?1:0)});await Task.Delay(250);var p=await ch.Request(0x010D,new byte[]{1,(byte)f});if(p.Length!=4||p[1]!=1||p[2]!=f||p[3]!=(value?1:0))throw new InvalidOperationException("La cuffia non ha confermato la modifica. Rileggi lo stato.");s.features[f]=value;message="Impostazione confermata dalla cuffia";}
  else if(action!="read")message=await ApplyHeadsetPro(ch,s,r,action);
  SelectHeadsetMonitor(id);if(s.features.TryGetValue(4,out bool wearEnabled))headsetWearEnabled=wearEnabled;ObserveHeadsetWear(id,s.wear);headsetNextPoll=Environment.TickCount64+2000;headsetFullPoll=Environment.TickCount64+5000;
  Send(new{type="headsetState",id,request,state=s,message});
 }catch(Exception ex){Log("headset control",ex);Send(new{type="headsetState",id,request,error=ex.Message});}finally{headsetBusy=false;}}
}
