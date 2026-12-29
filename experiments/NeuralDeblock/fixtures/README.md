# MP2/raw420 NUT regression

Synthetic 16x16 test pattern and silent mono audio, generated with FFmpeg:

```sh
ffmpeg -f lavfi -i testsrc2=size=16x16:rate=25 -f lavfi -i anullsrc=r=48000:cl=mono -t 0.12 -c:v rawvideo -pix_fmt yuv420p -c:a mp2 -b:a 64k -f nut mp2-raw420.nut
```

The MP2 frame code table uses an unsigned 10-byte match-time sentinel.
The old 9-byte varint limit rejects this stream before the first video frame.
The regression requires all three frames and byte-identical no-op relay output.
