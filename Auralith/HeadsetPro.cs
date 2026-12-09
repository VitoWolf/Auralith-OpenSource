using System.Text;
using System.Text.Json;

partial class Wolf {
 sealed record Gesture(int side,int button,int action,int function);
 sealed record EqBand(int hz,int db);
 sealed record EqSlot(int id,string name,int min,int max,bool selected,List<EqBand> bands);
 sealed record DynamicBand(int id,int min,int max,int value);
 static readonly int[] GestureFunctions={0,1,3,5,6,8,11,12,13,17};
 static readonly int[] EqFrequencies={62,250,1000,4000,8000,16000};
 static int Signed(byte x)=>unchecked((sbyte)x);
 static byte Wire(int x)=>unchecked((byte)x);
 static List<Gesture> ParseGestures(byte[] p){
  if(p.Length<2||p[0]!=0||p.Length!=2+4*p[1])throw new InvalidOperationException("Tabella gesti non valida");
  var result=new List<Gesture>();
  for(int i=2;i<p.Length;i+=4)result.Add(new Gesture(p[i],p[i+1],p[i+2],p[i+3]));
  if(result.Select(x=>(x.side,x.button,x.action)).Distinct().Count()!=result.Count)throw new InvalidOperationException("Gesti duplicati");
  return result;
 }
 static List<DynamicBand> ParseDynamic(byte[] p){
  if(p.Length<2||p[0]!=0||p.Length!=2+4*p[1])throw new InvalidOperationException("Tabella audio dinamico non valida");
  var result=new List<DynamicBand>();
  for(int i=2;i<p.Length;i+=4){int min=Signed(p[i]),max=Signed(p[i+1]),value=Signed(p[i+2]);if(min>max||value<min||value>max)throw new InvalidOperationException("Intervallo audio non valido");result.Add(new DynamicBand(p[i+3],min,max,value));}
  if(result.Select(x=>x.id).Distinct().Count()!=result.Count)throw new InvalidOperationException("Bande duplicate");
  return result;
 }
 static List<EqSlot> ParseCustom(byte[] p){
  if(p.Length<2||p[0]!=0)throw new InvalidOperationException("Tabella EQ non valida");
  int i=2;var list=new List<EqSlot>();var utf8=new UTF8Encoding(false,true);
  for(int n=0;n<p[1];n++){
   if(i+5>p.Length)throw new InvalidOperationException("Profilo EQ troncato");
   bool selected=p[i++]!=0;int min=Signed(p[i++]),max=Signed(p[i++]),id=p[i++],len=p[i++];
   if(i+len+1>p.Length)throw new InvalidOperationException("Nome EQ troncato");
   string name=utf8.GetString(p,i,len);i+=len;int count=p[i++];if(i+3*count>p.Length)throw new InvalidOperationException("Bande EQ troncate");
   var bands=new List<EqBand>();
   for(int k=0;k<count;k++){int hz=p[i]|p[i+1]<<8;int db=Signed(p[i+2]);i+=3;if(hz<=0||db<min||db>max)throw new InvalidOperationException("Banda EQ non valida");bands.Add(new EqBand(hz,db));}
   if(id<4||id>6||min>max||bands.Select(x=>x.hz).Distinct().Count()!=bands.Count||list.Any(x=>x.id==id))throw new InvalidOperationException("Profilo EQ non valido");
   list.Add(new EqSlot(id,name,min,max,selected,bands));
  }
  if(i!=p.Length)throw new InvalidOperationException("Dati EQ inattesi");
  return list;
 }
 static string FirmwareReport(byte[] p){
  if(p.Length<2||p[0]!=0)throw new InvalidOperationException("Versione firmware non restituita");
  // Only print an actual unambiguous ASCII version; retain the raw reply otherwise.
  string value=Encoding.ASCII.GetString(p,1,p.Length-1).Trim('\0',' ');
  if(System.Text.RegularExpressions.Regex.IsMatch(value,@"^[vV]?\d+(\.\d+){1,5}$"))return value;
  return "Risposta firmware (HEX): "+Convert.ToHexString(p.AsSpan(1));
 }
 async Task ReadHeadsetPro(TlChannel ch,HeadsetState s){
  try{s.gestures=ParseGestures(await ch.Request(0x0108,Array.Empty<byte>()));}catch(Exception ex){Log("headset gestures",ex);}
  try{s.customEq=ParseCustom(await ch.Request(0x0122,Array.Empty<byte>()));}catch(Exception ex){Log("headset custom EQ",ex);}
  try{s.dynamicAudio=ParseDynamic(await ch.Request(0x012C,Array.Empty<byte>()));}catch(Exception ex){Log("headset dynamic audio",ex);}
  try{s.firmware=FirmwareReport(await ch.Request(0x0105,Array.Empty<byte>()));}catch(Exception ex){Log("headset firmware",ex);}
 }
 async Task<string> ApplyHeadsetPro(TlChannel ch,HeadsetState s,JsonElement r,string action){
  if(action=="gesture"){
   int side=r.GetProperty("side").GetInt32(),gesture=r.GetProperty("gesture").GetInt32(),value=r.GetProperty("value").GetInt32();
   if(side is not (1 or 2)||gesture<2||gesture>6||!GestureFunctions.Contains(value)||!s.gestures.Any(x=>x.side==side&&x.button==1&&x.action==gesture))throw new InvalidOperationException("Gesto non disponibile");
   var expected=s.gestures.Select(x=>x.side==side&&x.button==1&&x.action==gesture?x with{function=value}:x).ToList();
   await ch.Request(0x0401,new byte[]{1,Wire(side),1,Wire(gesture),Wire(value)});await Task.Delay(250);
   var read=ParseGestures(await ch.Request(0x0108,Array.Empty<byte>()));
   if(read.Count!=expected.Count||!expected.All(read.Contains))throw new InvalidOperationException("La tabella gesti non coincide con quella richiesta. Rileggi lo stato.");
   s.gestures=read;return "Gesto confermato dalla cuffia";
  }
  if(action=="dynamic"){
   int id=r.GetProperty("band").GetInt32(),value=r.GetProperty("value").GetInt32();
   var band=s.dynamicAudio.SingleOrDefault(x=>x.id==id)??throw new InvalidOperationException("Banda non disponibile");
   if(value<band.min||value>band.max)throw new InvalidOperationException("Valore fuori intervallo");
   await ch.Request(0x041B,new byte[]{Wire(band.min),Wire(band.max),Wire(value),Wire(id)});await Task.Delay(250);
   s.dynamicAudio=ParseDynamic(await ch.Request(0x012C,Array.Empty<byte>()));
   if(!s.dynamicAudio.Any(x=>x.id==id&&x.value==value))throw new InvalidOperationException("Banda non confermata");
   return "Audio dinamico confermato dalla cuffia";
  }
  if(action=="customEq"){
   int id=r.GetProperty("slot").GetInt32();
   var slot=s.customEq.SingleOrDefault(x=>x.id==id)??throw new InvalidOperationException("Slot EQ non dichiarato");
   string name=r.GetProperty("name").GetString()??"";byte[] nameBytes=Encoding.UTF8.GetBytes(name);
   if(nameBytes.Length<1||nameBytes.Length>24||name.Any(char.IsControl))throw new InvalidOperationException("Nome EQ: da 1 a 24 byte UTF-8");
   int[] values=r.GetProperty("values").EnumerateArray().Select(x=>x.GetInt32()).ToArray();
   int[] frequencies=slot.bands.Count>0?slot.bands.Select(x=>x.hz).ToArray():s.customEq.FirstOrDefault(x=>x.bands.Count==6)?.bands.Select(x=>x.hz).ToArray()??EqFrequencies;
   // Empty slots often report zero/zero; use Air 8 documented range only for empty slots.
   int min=slot.bands.Count==0&&slot.min==0&&slot.max==0?-6:slot.min,max=slot.bands.Count==0&&slot.min==0&&slot.max==0?6:slot.max;
   if(frequencies.Length!=6||values.Length!=6||values.Any(x=>x<min||x>max))throw new InvalidOperationException("Bande EQ fuori intervallo");
   var payload=new List<byte>{(byte)(slot.bands.Count==0?1:2),Wire(min),Wire(max),Wire(id),Wire(nameBytes.Length)};
   payload.AddRange(nameBytes);payload.Add(6);
   for(int i=0;i<6;i++)payload.AddRange(new byte[]{Wire(frequencies[i]),Wire(frequencies[i]>>8),Wire(values[i])});
   await ch.Request(0x0418,payload.ToArray());await Task.Delay(300);
   s.customEq=ParseCustom(await ch.Request(0x0122,Array.Empty<byte>()));var confirmed=s.customEq.SingleOrDefault(x=>x.id==id);
   if(confirmed==null||confirmed.name!=name||!confirmed.bands.Select(x=>x.hz).SequenceEqual(frequencies)||!confirmed.bands.Select(x=>x.db).SequenceEqual(values))throw new InvalidOperationException("Profilo EQ non confermato");
   var active=await ch.Request(0x010F,Array.Empty<byte>());if(active.Length==2)s.eq=active[1];
   return "Profilo EQ salvato e riletto";
  }
  throw new InvalidOperationException("Operazione non supportata");
 }
}
