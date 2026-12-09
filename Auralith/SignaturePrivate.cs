partial class Wolf {
 bool signaturePrivate,signatureSuppressProviderHistory,signatureHistoryPreference=true;
 void SignatureSetPrivate(bool value){
  if(signaturePrivate==value){Send(new{type="signaturePrivateState",enabled=value});return;}
  if(value){SignatureResetRecovery();if(fullRestoring)FullResumeFailed("Ripristino annullato: ascolto privato attivato.");SignatureCancelOnlineLookup();signatureOnlineObserved=null;signatureHistoryPreference=historyEnabled;signatureSuppressProviderHistory=true;FlushFullSession();}
  signaturePrivate=value;if(value)SignatureClearWidget();historyEnabled=signatureHistoryPreference&&!value;
  SignatureTimelineResetObservation();lastRecorded="";alphaAt=0;alphaWasPlaying=false;alphaTrack="";
  if(value){discordTrack="";discordArtist="";discordPlaying=false;if(discordId!=""&&!discordBusy)_=DiscordUpdate();}
  Send(new{type="signaturePrivateState",enabled=value});
 }
}
