import SwiftUI
import WatchConnectivity
@main struct AuralithWatchApp:App{
 @StateObject private var remote=WatchRemote()
 var body:some Scene{WindowGroup{VStack(spacing:10){Text("Auralith").font(.headline);Text(remote.title).font(.caption).lineLimit(2);Text(remote.status).font(.caption2).foregroundStyle(.secondary);HStack{Button{remote.send("previous")}label:{Image(systemName:"backward.fill")};Button{remote.send(remote.playing ? "pause":"play")}label:{Image(systemName:remote.playing ? "pause.fill":"play.fill")};Button{remote.send("next")}label:{Image(systemName:"forward.fill")}}.buttonStyle(.bordered).disabled(!remote.ready);Text("Audio sull’iPhone").font(.caption2).foregroundStyle(.secondary)}.padding(4)}}
}
@MainActor final class WatchRemote:NSObject,ObservableObject,WCSessionDelegate{
 @Published var title="Apri Auralith su iPhone"
 @Published var status="Connessione…"
 @Published var playing=false
 @Published var ready=false
 private var allowed=false
 override init(){super.init();if WCSession.isSupported(){WCSession.default.delegate=self;WCSession.default.activate()}else{status="WatchConnectivity non disponibile"}}
 private func apply(_ data:[String:Any]){allowed=data["enabled"] as? Bool ?? false;title=allowed ? (data["title"] as? String ?? "Nessun brano"):"Autorizza il Watch su iPhone";playing=allowed&&(data["playing"] as? Bool ?? false);refresh()}
 private func refresh(){ready=allowed&&WCSession.default.isReachable;status=ready ? "iPhone raggiungibile":"Apri Auralith e abilita il telecomando"}
 func send(_ action:String){guard ready,WCSession.default.isReachable else{refresh();return};WCSession.default.sendMessage(["action":action],replyHandler:{[weak self] reply in let accepted=reply["accepted"] as? Bool ?? false;Task{@MainActor in self?.status=accepted ? "Comando inoltrato":"Comando rifiutato"}},errorHandler:{[weak self] _ in Task{@MainActor in self?.refresh()}})}
 nonisolated func session(_ session:WCSession,activationDidCompleteWith activationState:WCSessionActivationState,error:Error?){let data=session.receivedApplicationContext;Task{@MainActor in self.apply(data)}}
 nonisolated func sessionReachabilityDidChange(_ session:WCSession){Task{@MainActor in self.refresh()}}
 nonisolated func session(_ session:WCSession,didReceiveApplicationContext applicationContext:[String:Any]){Task{@MainActor in self.apply(applicationContext)}}
}
