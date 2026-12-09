import Foundation
import WatchConnectivity
@MainActor final class SignatureWatchBridge:NSObject,WCSessionDelegate {
 private var handle:((String)->Bool)?
 private var lastAt=Date.distantPast
 private var lastTitle=""
 private var lastPlaying=false
 private var enabled=false
 func configure(_ handler:@escaping (String)->Bool){handle=handler;guard WCSession.isSupported() else{return};WCSession.default.delegate=self;WCSession.default.activate()}
 func publish(title:String,playing:Bool,position:Double,duration:Double){enabled=true;guard WCSession.isSupported(),WCSession.default.activationState == .activated else{return};let now=Date();if title==lastTitle&&playing==lastPlaying&&now.timeIntervalSince(lastAt)<5{return};lastAt=now;lastTitle=title;lastPlaying=playing;try? WCSession.default.updateApplicationContext(["enabled":true,"title":String(title.prefix(160)),"playing":playing,"position":position.isFinite ? position:0,"duration":duration.isFinite ? duration:0,"at":now.timeIntervalSince1970])}
 func clear(){enabled=false;lastTitle="";lastAt=Date.distantPast;guard WCSession.isSupported(),WCSession.default.activationState == .activated else{return};try? WCSession.default.updateApplicationContext(["enabled":false])}
 nonisolated func session(_ session:WCSession,activationDidCompleteWith activationState:WCSessionActivationState,error:Error?){}
 nonisolated func sessionDidBecomeInactive(_ session:WCSession){}
 nonisolated func sessionDidDeactivate(_ session:WCSession){session.activate()}
 nonisolated func session(_ session:WCSession,didReceiveMessage message:[String:Any],replyHandler:@escaping ([String:Any])->Void){let action=message["action"] as? String ?? "";Task{@MainActor in let ok=self.enabled&&["play","pause","next","previous"].contains(action)&&(self.handle?(action) ?? false);replyHandler(["accepted":ok])}}
}
