# Acuan perilaku Bandicam

Analisis statis atas instalasi Bandicam Windows 8.3.1.2537 di `C:\Program Files (x86)\Bandicam`. REA mengidentifikasi `bdcam.exe` sebagai PE x86-64 dan menginventarisasi arsip antarmuka `data\skin.dat`. Definisi kontrol XML di dalam arsip dicocokkan dengan label pada `lang\English.ini`.

| Alur | Pengamatan dari instalasi |
| --- | --- |
| Pilih sumber | `popup/screen_mode.xml` memuat kontrol pemilihan area, persegi, layar penuh, jendela, sekitar kursor dan audio saja. `popup/screen_mode_fullscreen.xml` memuat pilihan monitor. `skin.xml` memuat pilihan layar, perangkat dan DirectX. |
| Rekam | `target/rect.xml` memuat tombol rekam, jeda, berhenti dan gambar. `skin.xml` memuat tampilan status, waktu rekam dan ukuran berkas. Label status tersedia pada `English.ini` baris 153–155. |
| Atur video dan gambar | `page_video.xml` memisahkan hotkey rekam/berhenti dari jeda, menyediakan sakelar kursor dan pengaturan format. `page_image.xml` memuat hotkey gambar dan pilihan PNG. Label MP4 ada di baris 352, FPS di baris 757. |
| Pilih perangkat | `device/device.xml` mendefinisikan pemilih perangkat dan tombol perekaman. Popup mikrofon dan speaker masing-masing memiliki pilihan perangkat, pengaturan volume, dan opsi menonaktifkan sumber. Baris 934–952 menyebut perangkat suara utama, mikrofon, dan pencampuran suara. |
| Temukan hasil | `page_general.xml` mendefinisikan pemilih dan pembuka folder tujuan. `page_outputs.xml` mendefinisikan daftar video, gambar, dan audio, serta kontrol putar dan buka. |

**Interpretasi untuk WinForms.** Kontrol tersebut menjadi acuan untuk alur memilih sumber, mengatur rekaman, memantau status, menghentikan rekaman, lalu membuka hasilnya. Pemilihan pustaka penangkap, encoder, dan cara menyimpan rekaman berjeda merupakan keputusan proyek WinForms. Daftar pengamatan di atas menggambarkan produk referensi.

**Komponen media.** REA mengidentifikasi `bdcap64.dll` sebagai PE32+ dan menginventarisasi 50 resource. Pemeriksaan tambahan dengan `dumpbin /imports` pada DLL yang sama menemukan impor Media Foundation `MFStartup`, `MFCreateMediaType`, `MFCreateMemoryBuffer`, `MFCreateSample`, dan `MFShutdown`. Impor ini menunjukkan dependensi pada API media Windows. Jalur eksekusi dan encoder yang dipilih Bandicam pada satu sesi rekaman tetap belum diketahui.

**Cakupan bukti.** Inventaris PE berisi 13 resource, termasuk ikon, versi dan manifest. Definisi kontrol diperiksa langsung di XML arsip skin. Analisis tidak menjalankan aplikasi referensi. Provider dekompilasi native tidak terkonfigurasi pada sesi REA ini. Algoritme codec, nilai bawaan tombol pintas, dan perilaku runtime Bandicam belum terverifikasi.

| Artefak atau operasi | Identitas |
| --- | --- |
| `bdcam.exe` · SHA-256 | `8417b75ee05691a4434a51566ab62d04e196bc7063f5c81cc8ef4d059ec4f9c4` |
| REA `inspect_pe_resources` | `ev_01b62cb7519e3bbf019b884af38ef2b0b49b7ef305f672f62ccaaae8a993b7f4` |
| `bdcap64.dll` · SHA-256 | `1d23e37ae4962953604a79e993f181b9b2cf5c3e883271aaa3acc2062a0fe1fd` |
| REA `inspect_pe_resources` untuk `bdcap64.dll` | `ev_88d35da5f684b0e496e57a0da727e6805c16403d84908eab7d681e7f95a03761` |
| `data\skin.dat` · SHA-256 | `553ffc306eeaabae9c7437b3cfc2b4205d6026ef68dc70a35048d7f7dd71f122` |
| REA `inspect_artifact` | `ev_d3303ba8a4885d5b582c9ad1b9d1b6f3d67e95c297aa57300eb0dbe5649c0cc6` |
| Manifest graf arsip REA | `agm_40728787e44e9edba48104e02d296f10878bdeed73115e5471138f2399292898` |
| `lang\English.ini` · SHA-256 | `77ac9788172c925a0f2f9c65dd8f4a551e1565cfa00632af75a19b886e17a23e` |
