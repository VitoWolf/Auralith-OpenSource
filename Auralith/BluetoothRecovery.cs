using Windows.Devices.Enumeration;
using Windows.Devices.Bluetooth;
using Windows.Devices.Bluetooth.GenericAttributeProfile;
using Windows.Storage.Streams;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;

partial class Wolf {
 bool batteryBusy;
 // Only documented AEP properties participate in enumeration. Battery is read independently.
 static readonly string[] BtAepProperties={"System.Devices.Aep.DeviceAddress","System.Devices.Aep.IsConnected"};
 const string ShellBattery="System.Devices.BatteryLife";
 [StructLayout(LayoutKind.Sequential)] struct BtPropertyKey { public Guid fmtid; public uint pid; }
 static BtPropertyKey BtKey(string guid,uint pid)=>new(){fmtid=new Guid(guid),pid=pid};
 [DllImport("cfgmgr32.dll",CharSet=CharSet.Unicode,ExactSpelling=true)] static extern uint CM_Get_Device_ID_List_SizeW(out uint len,string filter,uint flags);
 [DllImport("cfgmgr32.dll",CharSet=CharSet.Unicode,ExactSpelling=true)] static extern uint CM_Get_Device_ID_ListW(string filter,[Out] char[] buffer,uint len,uint flags);
 [DllImport("cfgmgr32.dll",CharSet=CharSet.Unicode,ExactSpelling=true)] static extern uint CM_Locate_DevNodeW(out uint dev,string id,uint flags);
 [DllImport("cfgmgr32.dll",ExactSpelling=true)] static extern uint CM_Get_DevNode_PropertyW(uint dev,ref BtPropertyKey key,out uint type,[Out] byte[] buffer,ref uint size,uint flags);
 static byte[]? BtReadProp(uint dev,BtPropertyKey key,uint expectedType){byte[] b=new byte[512];uint size=(uint)b.Length;return CM_Get_DevNode_PropertyW(dev,ref key,out uint type,b,ref size,0)==0&&type==expectedType&&size<=b.Length?b.Take((int)size).ToArray():null;}
 static string Mac(string? text){var s=Regex.Replace(text??"","[^a-fA-F0-9]","");return s.Length==12?s.ToUpperInvariant():"";}
 static string MacFromId(string id){var m=Regex.Match(id,@"(?:[0-9A-F]{2}:){5}[0-9A-F]{2}",RegexOptions.IgnoreCase);var d=Regex.Match(id,@"DEV_([0-9A-F]{12})",RegexOptions.IgnoreCase);if(d.Success)return Mac(d.Groups[1].Value);if(m.Success)return Mac(m.Value);return "";}
 sealed class PnpBt {public string address="";public Guid container;public int? battery;}
 static Dictionary<string,int> PnpBatteries(){
  var nodes=new List<PnpBt>();var result=new Dictionary<string,int>(StringComparer.OrdinalIgnoreCase);
  var bk=BtKey("104EA319-6EE2-4701-BD47-8DDBF425BBE5",2);var ak=BtKey("2BD67D8B-8BEB-48D5-87E0-6CDA3428040A",1);var ck=BtKey("8C7ED206-3F8A-4827-B3AB-AE9E1FAEFC6C",2);
  foreach(var filter in new[]{"BTHENUM","BTHLE","BTHHFENUM","BTHLEDEVICE"}){
   const uint flags=0x101; // enumerator + present
   if(CM_Get_Device_ID_List_SizeW(out uint len,filter,flags)!=0||len==0||len>1000000)continue;
   var buf=new char[(int)len];if(CM_Get_Device_ID_ListW(filter,buf,len,flags)!=0)continue;
   foreach(var id in new string(buf).Split('\0',StringSplitOptions.RemoveEmptyEntries)){
    if(CM_Locate_DevNodeW(out uint dev,id,0)!=0)continue;
    var a=BtReadProp(dev,ak,0x12);var mac=a==null?"":Mac(Encoding.Unicode.GetString(a).TrimEnd('\0'));if(mac=="")mac=MacFromId(id);
    var c=BtReadProp(dev,ck,0x0d);var b=BtReadProp(dev,bk,3);
    nodes.Add(new PnpBt{address=mac,container=c?.Length==16?new Guid(c):Guid.Empty,battery=b?.Length==1&&b[0]<=100?b[0]:null});
   }
  }
  foreach(var node in nodes.Where(n=>n.battery.HasValue)){
   if(node.address!="")result[node.address]=node.battery!.Value;
   // The HFP battery often resides on a different profile node than the main device.
   if(node.container!=Guid.Empty&&node.container!=new Guid("00000000-0000-0000-FFFF-FFFFFFFFFFFF"))
    foreach(var peer in nodes.Where(n=>n.container==node.container&&n.address!=""))result.TryAdd(peer.address,node.battery!.Value);
  }
  return result;
 }
 // Independent Win32 Classic enumeration, no WinRT property strings or active radio inquiry.
 [StructLayout(LayoutKind.Sequential)] struct BtSearch {public uint size;public int authenticated,remembered,unknown,connected,inquiry;public byte timeout;public IntPtr radio;}
 [StructLayout(LayoutKind.Sequential)] struct BtSystemTime {public ushort year,month,dayOfWeek,day,hour,minute,second,milliseconds;}
 [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)] struct BtInfo {public uint size;public ulong address;public uint deviceClass;public int connected,remembered,authenticated;public BtSystemTime lastSeen,lastUsed;[MarshalAs(UnmanagedType.ByValTStr,SizeConst=248)] public string name;}
 [DllImport("bthprops.cpl",SetLastError=true,ExactSpelling=true)] static extern IntPtr BluetoothFindFirstDevice(ref BtSearch search,ref BtInfo info);
 [DllImport("bthprops.cpl",SetLastError=true,ExactSpelling=true)] [return:MarshalAs(UnmanagedType.Bool)] static extern bool BluetoothFindNextDevice(IntPtr handle,ref BtInfo info);
 [DllImport("bthprops.cpl",ExactSpelling=true)] [return:MarshalAs(UnmanagedType.Bool)] static extern bool BluetoothFindDeviceClose(IntPtr handle);
 static List<BtRow> ClassicNative(){var rows=new List<BtRow>();var search=new BtSearch{size=(uint)Marshal.SizeOf<BtSearch>(),connected=1};var info=new BtInfo{size=(uint)Marshal.SizeOf<BtInfo>(),name=""};var h=BluetoothFindFirstDevice(ref search,ref info);if(h==IntPtr.Zero){int error=Marshal.GetLastWin32Error();if(error!=259&&error!=1168&&error!=0)throw new System.ComponentModel.Win32Exception(error);return rows;}try{do{if(info.connected!=0&&!string.IsNullOrWhiteSpace(info.name))rows.Add(new BtRow{id=info.address.ToString("X12"),name=info.name,connected=true});info.size=(uint)Marshal.SizeOf<BtInfo>();}while(BluetoothFindNextDevice(h,ref info));}finally{BluetoothFindDeviceClose(h);}return rows;}
 static async Task<T> BtWait<T>(Windows.Foundation.IAsyncOperation<T> operation,int seconds=4){using var ct=new CancellationTokenSource(TimeSpan.FromSeconds(seconds));return await operation.AsTask(ct.Token).WaitAsync(TimeSpan.FromSeconds(seconds+1));}
 sealed class BtRow {public string id{get;set;}="";public string name{get;set;}="";public bool connected{get;set;}public int? battery{get;set;}public string source{get;set;}="";}
 static int? BatteryValue(object? value)=>int.TryParse(value?.ToString(),out int n)&&n>=0&&n<=100?n:null;
 static async Task<int?> ReadGatt(DeviceInformation d){using var dev=await BtWait(BluetoothLEDevice.FromIdAsync(d.Id));if(dev==null||dev.ConnectionStatus!=BluetoothConnectionStatus.Connected)return null;var services=await BtWait(dev.GetGattServicesForUuidAsync(GattServiceUuids.Battery,BluetoothCacheMode.Cached));try{if(services.Status!=GattCommunicationStatus.Success)return null;foreach(var service in services.Services){var chars=await BtWait(service.GetCharacteristicsForUuidAsync(GattCharacteristicUuids.BatteryLevel));if(chars.Status!=GattCommunicationStatus.Success)continue;foreach(var ch in chars.Characteristics){if(!ch.CharacteristicProperties.HasFlag(GattCharacteristicProperties.Read))continue;var read=await BtWait(ch.ReadValueAsync(BluetoothCacheMode.Uncached));if(read.Status==GattCommunicationStatus.Success&&read.Value.Length>0){using var reader=DataReader.FromBuffer(read.Value);var n=reader.ReadByte();if(n<=100)return n;}}}return null;}finally{foreach(var service in services.Services)service.Dispose();}}
 async Task Bluetooth(){if(batteryBusy)return;batteryBusy=true;var rows=new Dictionary<string,BtRow>(StringComparer.OrdinalIgnoreCase);var errors=new List<string>();var notes=new List<string>();
  void Publish(bool scanning){Send(new{type="bluetooth",items=rows.Values.ToArray(),scanning,errors=errors.ToArray()});}
  BtRow Add(string id,string name){if(!rows.TryGetValue(id,out var row)){row=new BtRow{id=id,name=name,connected=true};rows[id]=row;}return row;}
  try{
   Publish(true);Dictionary<string,int> pnp=new();try{pnp=await Task.Run(PnpBatteries);notes.Add("PnP battery addresses="+pnp.Count);}catch(Exception ex){errors.Add("PnP: "+ex.Message);}
   try{var native=await Task.Run(ClassicNative);notes.Add("Classic native="+native.Count);foreach(var d in native){var row=Add(d.id,d.name);if(pnp.TryGetValue(d.id,out var value)){row.battery=value;row.source="Windows PnP/HFP";}}Publish(true);}catch(Exception ex){errors.Add("Classic Win32: "+ex.Message);}
   foreach(bool le in new[]{false,true}){
    try{
     string selector=le?BluetoothLEDevice.GetDeviceSelectorFromConnectionStatus(BluetoothConnectionStatus.Connected):BluetoothDevice.GetDeviceSelectorFromConnectionStatus(BluetoothConnectionStatus.Connected);
     DeviceInformationCollection list;
     try{list=await BtWait(DeviceInformation.FindAllAsync(selector,BtAepProperties,DeviceInformationKind.AssociationEndpoint));}
     catch(Exception ex){notes.Add((le?"LE":"Classic")+" basic fallback: "+ex.Message);list=await BtWait(DeviceInformation.FindAllAsync(selector,Array.Empty<string>(),DeviceInformationKind.AssociationEndpoint));}
     notes.Add((le?"LE":"Classic")+" connected="+list.Count);
     foreach(var d in list){
      if(string.IsNullOrWhiteSpace(d.Name))continue;
      string mac=d.Properties.TryGetValue(BtAepProperties[0],out var a)?Mac(a?.ToString()):"";if(mac=="")mac=MacFromId(d.Id);
      var row=Add(mac==""?d.Id:mac,d.Name);
      if(mac!=""&&pnp.TryGetValue(mac,out var v)){row.battery=v;row.source="Windows PnP/HFP";}
      Publish(true);
      if(row.battery==null){try{var extra=await BtWait(DeviceInformation.CreateFromIdAsync(d.Id,new[]{ShellBattery},DeviceInformationKind.AssociationEndpoint),2);if(extra!=null&&extra.Properties.TryGetValue(ShellBattery,out var value)){row.battery=BatteryValue(value);if(row.battery.HasValue)row.source="Windows";}}catch(Exception ex){notes.Add("Optional battery "+d.Name+": "+ex.Message);}}
      if(le&&row.battery==null){try{row.battery=await ReadGatt(d);if(row.battery.HasValue)row.source="GATT";}catch(Exception ex){notes.Add("GATT "+d.Name+": "+ex.Message);}}
      Publish(true);
     }
    }catch(Exception ex){errors.Add((le?"LE":"Classic WinRT")+": "+ex.Message);Publish(true);}
   }
  }catch(Exception ex){errors.Add(ex.Message);}finally{batteryBusy=false;DiscoverHeadsetMonitor(rows.Values);Publish(false);Log("bluetooth 10.6: "+rows.Count+" connected; "+string.Join("; ",notes.Concat(errors))+"; "+string.Join(", ",rows.Values.Select(r=>r.name+"="+(r.battery?.ToString()??"unknown")+" "+r.source)));}
 }
}
