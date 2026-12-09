using System.Diagnostics;
using System.Runtime.InteropServices;
using Microsoft.Web.WebView2.Core;

partial class Wolf {
 long webMemoryNext;
 readonly Dictionary<CoreWebView2,CoreWebView2MemoryUsageTargetLevel> webMemoryLevels=new();
 void ApplyWebMemoryPolicy(){
  long now=Environment.TickCount64;if(now<webMemoryNext)return;webMemoryNext=now+2000;
  try{
   var active=new HashSet<CoreWebView2>();
   void Apply(CoreWebView2? view,bool low){
    if(view==null)return;active.Add(view);
    var desired=low?CoreWebView2MemoryUsageTargetLevel.Low:CoreWebView2MemoryUsageTargetLevel.Normal;
    if(webMemoryLevels.TryGetValue(view,out var last)&&last==desired)return;
    try{view.MemoryUsageTargetLevel=desired;webMemoryLevels[view]=desired;}catch(Exception ex){Log("WebView memory target",ex);}
   }
   Apply(web.CoreWebView2,!IsVisible||WindowState==System.Windows.WindowState.Minimized||web.Visibility!=System.Windows.Visibility.Visible);
   foreach(var v in providerViews.Values)Apply(v.CoreWebView2,!IsVisible||WindowState==System.Windows.WindowState.Minimized||providerPanel.Visibility!=System.Windows.Visibility.Visible||v.Visibility!=System.Windows.Visibility.Visible);
   Apply(liveWeb?.CoreWebView2,false);
   foreach(var old in webMemoryLevels.Keys.Where(x=>!active.Contains(x)).ToArray())webMemoryLevels.Remove(old);
  }catch(Exception ex){Log("WebView memory policy",ex);}
 }
 [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)]
 struct BudgetProcessEntry {public uint size,usage,pid;public UIntPtr heap;public uint module,threads,parent;public int priority;public uint flags;[MarshalAs(UnmanagedType.ByValTStr,SizeConst=260)]public string exe;}
 [DllImport("kernel32.dll",EntryPoint="CreateToolhelp32Snapshot",SetLastError=true)]static extern IntPtr BudgetSnapshot(uint flags,uint pid);
 [DllImport("kernel32.dll",EntryPoint="Process32FirstW",CharSet=CharSet.Unicode,SetLastError=true)]static extern bool BudgetFirst(IntPtr h,ref BudgetProcessEntry entry);
 [DllImport("kernel32.dll",EntryPoint="Process32NextW",CharSet=CharSet.Unicode,SetLastError=true)]static extern bool BudgetNext(IntPtr h,ref BudgetProcessEntry entry);
 [DllImport("kernel32.dll",EntryPoint="CloseHandle",SetLastError=true)]static extern bool BudgetClose(IntPtr h);
 static void AddEngineDescendants(int root,HashSet<int> ids,Dictionary<int,string> roles){
  IntPtr snap=BudgetSnapshot(2,0);if(snap==new IntPtr(-1))return;
  try{
   var rows=new List<(int pid,int parent,string name)>();var e=new BudgetProcessEntry{size=(uint)Marshal.SizeOf<BudgetProcessEntry>()};
   if(BudgetFirst(snap,ref e)){do{rows.Add(((int)e.pid,(int)e.parent,e.exe));}while(BudgetNext(snap,ref e));}
   var seen=new HashSet<int>{root};var queue=new Queue<int>();queue.Enqueue(root);
   while(queue.Count>0){int parent=queue.Dequeue();foreach(var row in rows.Where(x=>x.parent==parent)){
    if(!seen.Add(row.pid))continue;
    try{using var child=Process.GetProcessById(row.pid);using var owner=Process.GetProcessById(parent);if(child.StartTime<owner.StartTime)continue;}catch{continue;}
    ids.Add(row.pid);roles[row.pid]="OpenTune / "+row.name;queue.Enqueue(row.pid);
   }}
  }finally{BudgetClose(snap);}
 }
}
