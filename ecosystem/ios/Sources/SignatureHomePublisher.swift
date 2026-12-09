import Foundation
import WidgetKit
@MainActor final class SignatureHomePublisher {
 private var last:SignatureHomeSnapshot?
 func publish(title:String,playing:Bool){let now=Date(),safe=String(title.prefix(160));guard !safe.isEmpty else{clear();return};if let old=last,old.title==safe,old.playing==playing,now.timeIntervalSince(old.updated)<120{return};let next=SignatureHomeSnapshot(title:safe,playing:playing,updated:now);guard let data=try? JSONEncoder().encode(next),let store=SignatureHomeSnapshot.store else{return};store.set(data,forKey:SignatureHomeSnapshot.key);last=next;WidgetCenter.shared.reloadTimelines(ofKind:SignatureHomeSnapshot.kind)}
 func clear(){SignatureHomeSnapshot.store?.removeObject(forKey:SignatureHomeSnapshot.key);last=nil;WidgetCenter.shared.reloadTimelines(ofKind:SignatureHomeSnapshot.kind)}
}
