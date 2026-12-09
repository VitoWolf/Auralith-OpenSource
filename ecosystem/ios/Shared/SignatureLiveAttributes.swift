import ActivityKit
import Foundation
struct SignatureLiveAttributes: ActivityAttributes {
 struct ContentState: Codable, Hashable {
  var title:String
  var playing:Bool
  var position:Double
  var duration:Double
 }
 var session:String
}
