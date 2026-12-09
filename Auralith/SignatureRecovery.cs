using System.Text.Json;
partial class Wolf {
 sealed record SignatureRecoveryState(FullSession Session,string Reason,long At,int Attempts);
 SignatureRecoveryState? signatureRecovery;
 static bool SignatureRecoverable(FullSession? x,string id,bool privateMode,long age)=>!privateMode&&FullValid(x)&&x!.Provider=="online"&&id!=""&&x.Id==id&&age>=0&&age<=300000;
 void SignatureResetRecovery(){if(signatureRecovery==null)return;signatureRecovery=null;SignatureSendRecovery();}
 void SignatureSendRecovery(){if(!ready)return;var r=signatureRecovery;Send(new{type="signatureRecovery",available=r!=null&&r.Attempts<3,reason=r?.Reason??"",title=r?.Session.Title??"",position=r?.Session.Position??0,attempts=r?.Attempts??0});}
 void SignatureObserveEngineExit(){if(!openTuneActive||fullSessionClosing)return;SignatureOfferRecovery("Motore musicale terminato",openTuneTrackId);}
 void SignatureObservePlayer(string error,string id){if(error!=""&&openTuneActive)SignatureOfferRecovery("Errore di riproduzione segnalato dal motore",id==""?openTuneTrackId:id);}
 void SignatureOfferRecovery(string reason,string id){
  if(signatureRecovery?.Session.Id==id||!SignatureRecoverable(fullSession,id,signaturePrivate,Environment.TickCount64-fullLastWrite))return;
  signatureRecovery=new(fullSession!,reason,Environment.TickCount64,0);SignatureSendRecovery();Notice(reason+" · Ripristina dalla coda o dal Command Center");
 }
 void SignatureRecoveryMedia(string id,bool isPlaying){var r=signatureRecovery;if(r!=null&&(id!=r.Session.Id||isPlaying&&!fullRestoring&&Environment.TickCount64-r.At>10000))SignatureResetRecovery();}
 async Task SignatureRecoveryCommand(JsonElement r){
  string action=FS(r,"action");if(action=="read"){SignatureSendRecovery();return;}if(action=="dismiss"){SignatureResetRecovery();return;}
  if(action!="retry"||signaturePrivate||signatureRecovery is not {} saved||saved.Attempts>=3||fullRestoring)return;
  if(localTrack!=null||openTuneActive&&openTuneTrackId!=saved.Session.Id){SignatureResetRecovery();return;}
  if(!SignatureRecoverable(saved.Session,saved.Session.Id,signaturePrivate,Environment.TickCount64-saved.At)){SignatureResetRecovery();Notice("Checkpoint scaduto");return;}
  signatureRecovery=saved with{Attempts=saved.Attempts+1};fullSession=saved.Session;fullAwaiting=true;SignatureSendRecovery();await ResumeFullSession();
 }
 static void VerifySignatureRecovery(){var x=new FullSession("online","id","Title","Artist","","",20,180);if(!SignatureRecoverable(x,"id",false,5000)||SignatureRecoverable(x,"different",false,5000)||SignatureRecoverable(x,"id",true,5000)||SignatureRecoverable(x,"id",false,300001)||SignatureRecoverable(x with{Provider="local"},"id",false,100))throw new InvalidOperationException("Recovery policy failed");}
}
