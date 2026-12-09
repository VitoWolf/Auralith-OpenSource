using System.IO;
using System.Text.Json;
using System.Text.RegularExpressions;

partial class Wolf {
 sealed record SignatureOnlineQueue(string[] Ids,int Index);
 const int SignatureResumeQueueLimit=20;
 SignatureOnlineQueue? signatureOnlineObserved;
 TaskCompletionSource<bool>? signatureOnlineLookup;
 string signatureOnlineLookupQuery="";
 int signatureOnlineResumeEpoch;
 static bool SignatureOnlineId(string? id)=>id!=null&&Regex.IsMatch(id,@"\A[A-Za-z0-9_-]{11}\z");
 static bool SignatureOnlineValid(SignatureOnlineQueue? q,string? current)=>q is {Ids:{Length:>0 and <=SignatureResumeQueueLimit}}&&q.Index>=0&&q.Index<q.Ids.Length&&q.Ids.All(SignatureOnlineId)&&q.Ids[q.Index]==current;
 static bool SignatureOnlineEqual(SignatureOnlineQueue? a,SignatureOnlineQueue? b)=>a==null?b==null:b!=null&&a.Index==b.Index&&a.Ids.SequenceEqual(b.Ids);
 static SignatureOnlineQueue? SignatureOnlineParse(JsonElement root,SignatureOnlineQueue? previous){
  if(!root.TryGetProperty("index",out var indexValue)||!indexValue.TryGetInt32(out int index))return null;
  string current=FS(root,"id");
  string[]? ids=previous?.Ids;
  if(root.TryGetProperty("queue",out var queue)){
   if(queue.ValueKind!=JsonValueKind.Array||queue.GetArrayLength()>SignatureResumeQueueLimit)return null;
   ids=queue.EnumerateArray().Select(x=>FS(x,"id")).ToArray();
  }
  if(ids==null)return null;
  var candidate=new SignatureOnlineQueue(ids,index);
  return SignatureOnlineValid(candidate,current)?candidate:null;
 }
 void SignatureObserveOnlineQueue(JsonElement root){
  if(signaturePrivate){signatureOnlineObserved=null;return;}
  if(FF(root,"loading")||FS(root,"error")!="")return;
  var next=SignatureOnlineParse(root,signatureOnlineObserved);
  signatureOnlineObserved=next;
  if(fullRestoring||fullAwaiting||!openTuneActive||fullSession is not {Provider:"online"} saved||saved.Id!=FS(root,"id")||saved.Id!=openTuneTrackId)return;
  if(SignatureOnlineEqual(saved.Queue,next))return;
  fullSession=saved with{Queue=next};FlushFullSession();
 }
 void SignatureOnlineSearchResult(JsonElement root){
  if(signatureOnlineLookup is not {} waiter||FS(root,"query")!=signatureOnlineLookupQuery)return;
  string id=signatureOnlineLookupQuery.Split('=')[^1];
  bool found=root.TryGetProperty("tracks",out var tracks)&&tracks.ValueKind==JsonValueKind.Array&&tracks.EnumerateArray().Any(t=>FS(t,"id")==id);
  waiter.TrySetResult(found);
 }
 void SignatureCancelOnlineLookup(){
  signatureOnlineResumeEpoch++;signatureOnlineLookup?.TrySetResult(false);
  signatureOnlineLookup=null;signatureOnlineLookupQuery="";
 }
 static bool SignatureResumeCurrent(int epoch,int current,bool restoring,bool closing)=>epoch==current&&restoring&&!closing;
 bool SignatureOnlineCanContinue(int epoch,FullSession session)=>SignatureResumeCurrent(epoch,signatureOnlineResumeEpoch,fullRestoring,fullSessionClosing)&&!signaturePrivate&&ReferenceEquals(fullSession,session);
 async Task<bool> SignatureRestoreOnlineQueue(FullSession saved,int epoch){
  if(!SignatureOnlineValid(saved.Queue,saved.Id)||saved.Queue!.Ids.Length<=1||signaturePrivate)return false;
  if(!SignatureOnlineCanContinue(epoch,saved))return false;
  fullDeadline=Environment.TickCount64+65000;
  var queue=saved.Queue!;
  // Rehydrate the engine's exact-ID cache; never pass a partially resolved list to playMany.
  foreach(string id in queue.Ids.Distinct()){
   if(!SignatureOnlineCanContinue(epoch,saved))return false;
   var waiter=new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
   signatureOnlineLookup=waiter;signatureOnlineLookupQuery="https://www.youtube.com/watch?v="+id;
   try{
    using var payload=JsonDocument.Parse(JsonSerializer.Serialize(new{query=signatureOnlineLookupQuery}));
    OpenTuneWrite("search",payload.RootElement);
    var completed=await Task.WhenAny(waiter.Task,Task.Delay(3000));
    if(completed!=waiter.Task||!await waiter.Task||!SignatureOnlineCanContinue(epoch,saved))return false;
   }finally{if(ReferenceEquals(signatureOnlineLookup,waiter)){signatureOnlineLookup=null;signatureOnlineLookupQuery="";}}
  }
  if(!SignatureOnlineCanContinue(epoch,saved))return false;
  using var request=JsonDocument.Parse(JsonSerializer.Serialize(new{ids=queue.Ids,index=queue.Index}));
  OpenTuneWrite("playMany",request.RootElement);
  fullDeadline=Environment.TickCount64+25000;
  return true;
 }
 static void VerifySignatureOnlineResume(){
  const string a="abcdefghijk",b="ABCDEFGHIJK";
  using var doc=JsonDocument.Parse("""{"id":"ABCDEFGHIJK","index":1,"queue":[{"id":"abcdefghijk"},{"id":"ABCDEFGHIJK"}]}""");
  var q=SignatureOnlineParse(doc.RootElement,null);
  if(!SignatureOnlineValid(q,b)||q!.Ids.Length!=2||SignatureOnlineValid(q,a)||SignatureOnlineValid(q with{Index=2},b))throw new InvalidOperationException("Online queue identity validation failed");
  using var delta=JsonDocument.Parse("""{"id":"abcdefghijk","index":0}""");
  if(!SignatureOnlineValid(SignatureOnlineParse(delta.RootElement,q),a))throw new InvalidOperationException("Online queue delta failed");
  using var invalid=JsonDocument.Parse("""{"id":"ABCDEFGHIJK","index":1,"queue":[{"id":"wrong"},{"id":"ABCDEFGHIJK"}]}""");
  if(SignatureOnlineParse(invalid.RootElement,q)!=null||SignatureOnlineValid(new(Enumerable.Repeat(b,21).ToArray(),0),b))throw new InvalidOperationException("Invalid online queue accepted");
  if(!SignatureOnlineEqual(q,new(new[]{a,b},1))||SignatureOnlineEqual(q,new(new[]{a,b},0)))throw new InvalidOperationException("Online queue equality failed");
  if(!SignatureResumeCurrent(2,2,true,false)||SignatureResumeCurrent(1,2,true,false)||SignatureResumeCurrent(2,2,false,false)||SignatureResumeCurrent(2,2,true,true))throw new InvalidOperationException("Resume cancellation guard failed");
  var old=new FullSession("online",b,"Title","Artist","","",1,100);
  if(!FullValid(old)||!FullValid(old with{Queue=q})||FullValid(old with{Queue=q with{Index=0}}))throw new InvalidOperationException("Online queue checkpoint validation failed");
 }
}
