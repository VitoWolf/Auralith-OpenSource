# Alpha 0.0.1 compatibility and validation

This is a candidate, not a fully hardware-tested release. Legacy 10.x is preserved. The Alpha updater only considers v0.x.y-alpha prereleases. Initial transition is a manually launched installer, preserving data and rollback. No firmware writes or driver installation.

Nova Pro Wireless USB IDs 1038:12E0, 12E5, 225D; HID interface 4, report ID 6. Read B0 and 20 first. Writes BD, B9, 39, 2E/33 are read back before save 09; ChatMix 45 requires matching 07/45 notification and separate Game/Chat routing. References: https://github.com/Swiftlyx/OpenChatMix and https://github.com/TimP4w/HaloDaemon-plugins/blob/main/steelseries_arctis/docs/protocol.md (wire protocol facts; independent implementation). HIDSharp 2.1.0. No unknown commands or firmware flashing.

Audio Studio uses Windows endpoint/session controls and local profiles for output/volume/mute; output switching uses undocumented PolicyConfig COM, may be restricted by Windows version or policy. Discord requires an application ID and desktop client; opt-in only. CPU and RAM show main process only. Stats are recorded from playback state since Alpha and are approximate.

AirPods, Sony and Bose advanced proprietary control remains pending; generic Windows volume, Bluetooth battery when available, and routing are supported. AirPods AAP implementations may require signed drivers; do not disable Secure Boot or enable test signing. No firmware updates.

Hardware checklist: unplug/reconnect base, confirm headset/spare battery states, compare ANC/ambient and sidetone with base screen, compare ten-band EQ readback, test ChatMix only with routed Game/Chat endpoints, test rollback, output change, profiles, session mute/volume, Discord desktop connection, and Realme regression.
