# Authorized native catalog v1
Import a local JSON manifest into Android or iOS. Only use sources you own or are authorized to stream. No remote URL discovery or authentication bypass. The manifest is held in memory; no URLs go to Connect or persisted playback sessions.

Schema: format = auralith-authorized-catalog-v1, tracks = 1..500 unique entries. id matches [A-Za-z0-9._-]{1,80}; title and artist are required strings, album optional, URL HTTPS without credentials/fragment. Maximum manifest 1 MiB. Example placeholder URL (replace with your own accessible audio):
```json
{"format":"auralith-authorized-catalog-v1","tracks":[{"id":"my-track-1","title":"My recording","artist":"My artist","album":"My album","url":"https://example.com/my-recording.mp3"}]}
```
Search matches all whitespace-separated terms across title, artist, album. Selecting a result starts the filtered queue at that recording. This is not a commercial catalog integration.

The same manifest can now be imported into the independent Web player at `/player`, with session-only search and queue playback. A maximum of 200 tracks can be queued at once. There is no commercial provider integration or transfer of stream URLs to the relay API.
