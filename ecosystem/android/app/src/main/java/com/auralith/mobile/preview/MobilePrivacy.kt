package com.auralith.mobile.preview

/** Session-only application privacy; all components run in the same process. */
object MobilePrivacy {
 const val ACTION="com.auralith.mobile.PRIVATE"
 @Volatile var active=false
}
