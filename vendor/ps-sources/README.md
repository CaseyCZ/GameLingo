# PlayStation source snapshots

Each Git pack holds one upstream commit and its tracked tree, including original license files, symlinks and executable bits. Its filename is the commit ID. From a GameLingo checkout, materialize the desired source in a fresh directory:

```sh
python3 tools/prepare_ps_sources.py 482611539977496cad047560c9bc1ebc5809a566 /tmp/gamelingo-ps-ios
python3 tools/prepare_ps_sources.py f814cf69d636f149ad5a3cfffd19cb22da90beda /tmp/gamelingo-ps-android
```

The first revision is [TP Play](https://github.com/mB14ck22/tp-play/commit/482611539977496cad047560c9bc1ebc5809a566). The second is [Chiaki-TV](https://github.com/505e06b2/Chiaki-TV/commit/f814cf69d636f149ad5a3cfffd19cb22da90beda). For each enabled submodule the parent commit supplies the expected Git object ID. Android uses Oboe, GF-Complete, Jerasure and nanopb. iOS uses curl, GF-Complete, Jerasure and its own pinned nanopb revision. The restore step reads only these local packs and configures no remote. To review the code, use the unpacked directory or Git commands such as `git show HEAD:COPYING` in that directory.

The packs cover the PS repositories and their selected submodules. The platform workflows separately resolve compiler tools, language packages and third-party library releases.
