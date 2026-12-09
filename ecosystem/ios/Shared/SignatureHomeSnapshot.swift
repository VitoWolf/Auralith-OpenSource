import Foundation
struct SignatureHomeSnapshot: Codable, Equatable {
 let title:String
 let playing:Bool
 let updated:Date
 static let group="group.com.auralith.mobile.preview"
 static let key="auralith-home-widget-v1"
 static let kind="AuralithHomeWidget"
 static var store:UserDefaults?{UserDefaults(suiteName:group)}
 static func read(now:Date=Date())->SignatureHomeSnapshot?{guard let raw=store?.data(forKey:key),raw.count<4096,let value=try? JSONDecoder().decode(Self.self,from:raw),value.updated<=now,now.timeIntervalSince(value.updated)<900,!value.title.isEmpty else{return nil};return value}
}
