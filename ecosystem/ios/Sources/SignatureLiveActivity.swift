import ActivityKit
import Foundation
@MainActor final class SignatureLiveActivity {
 private var activity:Activity<SignatureLiveAttributes>?
 private var last:SignatureLiveAttributes.ContentState?
 private var lastAt=Date.distantPast
 var active:Bool{guard let a=activity else{return false};return a.activityState == .active || a.activityState == .stale}
 func endPrevious(){let old=Activity<SignatureLiveAttributes>.activities;Task{for item in old{await item.end(nil,dismissalPolicy:.immediate)}}}
 private func sanitized(_ s:SignatureLiveAttributes.ContentState)->SignatureLiveAttributes.ContentState{let d=s.duration.isFinite ? max(0,min(s.duration,86400)):0;let p=s.position.isFinite ? max(0,min(s.position,d)):0;return .init(title:String(s.title.prefix(160)),playing:s.playing,position:p,duration:d)}
 func start(state:SignatureLiveAttributes.ContentState)throws{guard ActivityAuthorizationInfo().areActivitiesEnabled else{throw NSError(domain:"AuralithLiveActivity",code:1,userInfo:[NSLocalizedDescriptionKey:"Live Activities disattivate in iOS"])};let s=sanitized(state);let content=ActivityContent(state:s,staleDate:Date().addingTimeInterval(30));activity=try Activity.request(attributes:SignatureLiveAttributes(session:UUID().uuidString),content:content,pushType:nil);last=s;lastAt=Date()}
 func publish(state:SignatureLiveAttributes.ContentState){guard let a=activity,active else{activity=nil;return};let s=sanitized(state),now=Date();if let old=last,old.title==s.title,old.playing==s.playing,abs(old.duration-s.duration)<1,now.timeIntervalSince(lastAt)<10{return};last=s;lastAt=now;Task{await a.update(ActivityContent(state:s,staleDate:now.addingTimeInterval(30)))}}
 func stop(){let a=activity;activity=nil;last=nil;Task{if let a=a{await a.end(nil,dismissalPolicy:.immediate)}}}
}
