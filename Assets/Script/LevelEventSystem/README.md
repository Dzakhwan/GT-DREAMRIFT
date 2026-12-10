# Level Event System — Panduan Level Designer

Sistem untuk membuat kejadian di level (monster muncul, gerbang terbuka, kamera menyorot sesuatu, dan sebagainya) **tanpa menulis script baru**. Semua diatur di Inspector.

```
Level Event Trigger  ──aktif──▶  Level Event Sequence  ──menjalankan──▶  Langkah 1 → Langkah 2 → ...
(area + aturan Player)           (daftar langkah berurutan)              (Camera, Spawn, Enemy, Audio, ...)
```

- **Level Event Trigger**: area (collider *Is Trigger*) yang mendeteksi Player, plus aturan Once/Repeatable/Cooldown.
- **Level Event Sequence**: daftar langkah yang dijalankan dari atas ke bawah.
- **Langkah (Action)**: satu aksi, misalnya fokus kamera, spawn monster, atau putar suara. Pilih lewat tombol **+** di daftar langkah.

Kode ada di `Assets/Script/LevelEventSystem/`.

---

## 1. Membuat event pertama (5 menit)

1. Di Hierarchy klik kanan → **Level Events** → pilih template:
   - **Empty Trigger**: trigger kosong.
   - **Monster Ambush**, **Ancient Gate**, **Discover Waterfall**, **Hidden Treasure**: trigger yang sudah berisi langkah contoh dan titik bantu (SpawnPoint, CameraPoint, dll.).

   Menu yang sama ada di menu bar **GameObject → Level Events**. Objek dibuat di tengah Scene View dan menempel ke tanah; jika klik kanan pada sebuah objek, event dibuat sebagai child objek itu. Bisa di-Undo.
2. Pindahkan objek ke tempat yang diinginkan. Ubah ukuran area lewat **Box Collider → Size** (kotak hijau di Scene View).
3. Pindahkan titik bantu (child `SpawnPoint`, `CameraPoint`, `GateFocus`, ...) ke posisi yang pas.
4. Lihat komponen **Level Event Sequence**. Langkah yang belum lengkap diberi **kotak kuning** yang menjelaskan apa yang perlu diisi, misalnya "Prefab belum diisi."
5. Tekan Play dan masuk ke area. Untuk mencoba tanpa berjalan ke sana, tekan **Activate Now** di komponen Level Event Trigger (hanya muncul saat Play Mode).

> Tip: tulis **Note** di setiap langkah. Catatan tampil di judul langkah sehingga designer lain langsung paham maksudnya.

---

## 2. Level Event Trigger

| Field | Fungsi |
|---|---|
| **Player Tag** | Tag Player (default `Player`). Kosongkan untuk menerima objek apa pun yang lolos filter layer. |
| **Player Layers** | Hanya objek di layer ini yang bisa mengaktifkan trigger. |
| **Check Parent Objects** | Jika yang masuk adalah collider child Player (mis. senjata), cek juga root/Rigidbody-nya. |
| **Activate On** | `OnPlayerEnter` (saat masuk), `OnPlayerExit` (saat keluar), `ManualOnly` (hanya dari script/UnityEvent, mis. tombol interaksi). |
| **Trigger Mode** | `Once`: hanya sekali. `Repeatable`: bisa berulang. |
| **Cooldown** | Jeda minimal (detik) antar aktivasi untuk mode Repeatable. |
| **Start Enabled** | Matikan agar trigger diam sampai diaktifkan oleh event lain (lihat *Menghubungkan event*). |
| **Sequence** | Sequence yang dijalankan. Otomatis terisi Sequence di objek yang sama. |
| **Block While Running** | Tolak aktivasi baru selama sequence masih berjalan (disarankan tetap aktif). |
| **Cancel Sequence On Exit** | Batalkan sequence jika Player keluar area. Kamera dan kontrol Player tetap dipulihkan. |
| **On Activated / On Player Enter / On Player Exit** | UnityEvent untuk sambungan tambahan. |
| **Log Events** | Tulis log ke Console saat trigger aktif atau ditolak (beserta alasannya). |

**Warna gizmo saat Play:** hijau = siap, kuning = sequence berjalan, merah = Once sudah terpakai, oranye = cooldown, abu-abu = nonaktif.

Inspector trigger menampilkan peringatan beserta tombol perbaikan: collider hilang, collider bukan *Is Trigger*, tag tidak ada, atau sequence kosong.

---

## 3. Level Event Sequence

**Daftar langkah**
- **+** (panah kecil) membuka menu kategori langkah. **−** menghapus langkah yang dipilih.
- Seret **≡** untuk mengubah urutan. Klik kanan judul langkah untuk Duplicate, Move Up/Down, atau Remove.
- Centang di kanan judul = langkah aktif. Hilangkan centang untuk **melewati** langkah tanpa menghapusnya (judul menjadi abu-abu).
- Klik judul untuk membuka atau menutup detail langkah.

**Field yang ada di setiap langkah**

| Field | Fungsi |
|---|---|
| **Note** | Catatan untuk designer, tampil di judul. |
| **Delay Before** | Jeda (detik) sebelum langkah ini dijalankan. |
| **Wait For Completion** | Aktif: langkah berikutnya menunggu langkah ini selesai. Mati: langkah berikutnya langsung jalan bersamaan (paralel), misalnya suara auman sambil kamera tetap bergerak. Sequence baru dianggap selesai setelah semua langkah paralel selesai. |

**Pengaturan sequence**

| Field | Fungsi |
|---|---|
| **Use Unscaled Time** | Jeda tetap berjalan walau game di-pause (`Time.timeScale = 0`). |
| **On Action Error** | `SkipAndContinue` (default): langkah yang error dilewati. `StopSequence`: sequence dihentikan. |
| **Restart If Running** | `Play()` saat masih berjalan akan memulai ulang. Jika mati, permintaan diabaikan. |
| **Player Override** | Player untuk sequence yang dijalankan tanpa trigger. |
| **On Started / On Completed / On Cancelled** | UnityEvent saat sequence mulai, selesai, atau dibatalkan/gagal. |
| **Verbose Logs** | Tulis log setiap langkah ke Console. |

**Saat Play Mode:** langkah yang sedang berjalan disorot hijau, status dan waktu berjalan ditampilkan, dan tersedia tombol **▶ Play (debug)** serta **■ Stop**.

---

## 4. Target: memilih objek tanpa menyeret referensi

Banyak langkah punya field target berupa dropdown **sumber**:

| Sumber | Artinya |
|---|---|
| **Explicit** | Objek yang diseret ke slot (objek di scene). |
| **Player** | Player yang memicu event. |
| **Instigator** | Objek yang mengaktifkan trigger (biasanya Player). |
| **Trigger** | Objek trigger itu sendiri (posisi area). |
| **Last Spawned** | Objek terakhir yang dimunculkan oleh langkah **Spawn/Prefab** di sequence ini. |
| **Spawned By Id** | Semua objek hasil spawn dengan **Spawn ID** tertentu, misalnya `monster`. |

Dengan *Last Spawned* dan *Spawned By Id*, langkah setelah spawn (Animator, Audio, Enemy) bisa langsung memakai monster yang baru muncul.

---

## 5. Daftar langkah

### Flow
| Langkah | Fungsi |
|---|---|
| **Flow/Wait** | Tunggu sekian detik. |
| **Flow/Play Sequence** | Jalankan sequence lain (potongan event yang dipakai di banyak tempat), opsional ditunggu sampai selesai. Sequence tidak bisa memanggil dirinya sendiri. |

### Player
| Langkah | Fungsi |
|---|---|
| **Player/Control** | `Lock`: Player tidak bisa bergerak, melihat, melompat, atau menyerang. `Unlock`: kontrol dikembalikan. Kunci **selalu dilepas otomatis** saat sequence selesai atau dibatalkan, walaupun langkah Unlock lupa ditambahkan. Aman jika dua event mengunci Player bersamaan: kontrol baru kembali setelah keduanya selesai. |

### Camera (Cinemachine 3)
| Langkah | Fungsi |
|---|---|
| **Camera/Focus** | Sorot sebuah objek. **Cinematic Camera** kosong = kamera sementara dibuat otomatis di **Camera Point** (atau Focus Target + Camera Offset) dan menghadap **Focus Target**. Bisa juga memakai CinemachineCamera yang sudah ditaruh di scene. Atur **Blend Style/Duration**, **Priority** (harus > 10, prioritas PlayerFollowCamera), dan **Wait For Blend**. **Hold Duration + Return After Hold** membuat fokus sementara yang kembali sendiri. |
| **Camera/Return** | Kembali ke kamera gameplay dengan blend yang dipilih. Kamera sementara dihapus otomatis. |

Kamera juga dikembalikan otomatis saat sequence selesai atau dibatalkan.

### Spawn
| Langkah | Fungsi |
|---|---|
| **Spawn/Prefab** | Munculkan prefab di **Spawn Point** (kosong = posisi trigger). Opsi: offset, rotasi (`SpawnPoint`, `Prefab`, `FacePlayer`, `Custom`), parent, **Count** + spread radius, **Snap To NavMesh** (penting untuk musuh), **Spawn ID**, dan **Destroy If Cancelled**. |
| **Spawn/Destroy** | Hapus atau nonaktifkan objek (default: Last Spawned), opsional dengan delay. Player tidak pernah dihapus. |

### Enemy
| Langkah | Fungsi |
|---|---|
| **Enemy/Control** | `HoldInPlace`: musuh diam dan tidak mendeteksi Player (mis. saat cutscene/mengaum). `StartChase`: musuh langsung mengejar target (default Player) walaupun target di luar radius deteksi, selama **Forced Chase Duration** atau selamanya (**Chase Forever**). `Release`: kembali ke AI normal. Target musuh default: Last Spawned. Bekerja dengan `EnemyAIController` yang sudah ada. Hold dilepas otomatis saat sequence berakhir. |

### Animator
| Langkah | Fungsi |
|---|---|
| **Animator/Set Parameter** | Set parameter `Trigger`, `ResetTrigger`, `Bool`, `Int`, `Float`, atau `PlayState` (crossfade langsung ke state). Target bisa objek hasil spawn. **Wait After** = tunggu animasi sebelum lanjut. Jika Animator, parameter, atau tipenya tidak cocok, muncul warning dan langkah dilewati (game tidak error). |

### Audio
| Langkah | Fungsi |
|---|---|
| **Audio/Play Clip** | Putar klip dengan volume, pitch (+ variasi acak), spatial blend, jarak min/max, dan mixer group. Sumber suara diatur lewat **Play At** (mis. Last Spawned agar suara keluar dari monster), opsional mengikuti objek tersebut. **Wait Until Finished** = tunggu klip selesai. |
| **Audio/Audio Source** | Kontrol AudioSource di scene: `Play`, `Stop`, `Pause`, `UnPause`, atau `ChangeClip` (fade out klip lama lalu fade in klip baru, cocok untuk mengganti ambience atau musik). |

### Object
| Langkah | Fungsi |
|---|---|
| **Object/Set Active** | Activate/Deactivate/Toggle daftar GameObject (pintu, peti, objek tersembunyi, panel UI), plus target dari context. |
| **Object/Particle System** | `Play`, `Stop`, `StopAndClear`, `Restart` (opsional termasuk child dan mengaktifkan GameObject-nya). |
| **Object/Set Component Enabled** | Enable/Disable/Toggle komponen (script, Light, Collider, Renderer). Seret **header komponen**, bukan GameObject. |
| **Object/Move Transform** | Gerakkan atau putar objek dengan durasi dan kurva easing, ke Transform tujuan atau dengan offset. Cocok untuk gerbang atau pintu tanpa animasi. |

### Custom
| Langkah | Fungsi |
|---|---|
| **Custom/Unity Event** | Panggil method apa pun lewat UnityEvent, misalnya memulai quest, menyimpan game, atau membuka dialog. Ada versi yang mengirim objek dari context (mis. Last Spawned). |

---

## 6. Contoh event lengkap

### Monster Ambush (template "Monster Ambush")
Player masuk area → kamera menyorot titik spawn → monster muncul dan mengaum → kamera kembali → monster mengejar.

| # | Langkah | Pengaturan penting |
|---|---|---|
| 1 | Player/Control | Lock |
| 2 | Camera/Focus | Focus Target = `SpawnPoint`, Camera Point = `CameraPoint`, blend 1 s |
| 3 | Spawn/Prefab | Prefab = monster, Spawn Point = `SpawnPoint`, Spawn ID = `monster`, Snap To NavMesh |
| 4 | Enemy/Control | HoldInPlace, target Last Spawned (monster tidak langsung menyerang) |
| 5 | Animator/Set Parameter | Target Last Spawned, Trigger `Roar`, Wait After 1.5 s |
| 6 | Audio/Play Clip | Klip auman, Play At = Last Spawned, Wait For Completion **mati** (paralel) |
| 7 | Flow/Wait | 1 s |
| 8 | Camera/Return | blend 1 s |
| 9 | Player/Control | Unlock |
| 10 | Enemy/Control | StartChase, target Spawned By Id `monster`, chase target Player, 15 s |

Yang perlu diisi: **Prefab** monster dan **Audio Clip** auman. Jika monster tidak punya Animator dengan trigger `Roar`, matikan langkah 5. Contoh di Level 1 memakai slime (tanpa Animator), jadi langkah 5 dimatikan.

### Ancient Gate (template "Ancient Gate")
Lock → Focus ke `GateFocus` → Animator `Open` (nonaktif secara default) **atau** Move Transform (angkat gerbang 4.5 m dalam 2.5 s) → suara gerbang → Wait → Return → Unlock.
Isi **Target** di Move Transform dengan model gerbang. Jika gerbang punya animasi, aktifkan langkah Animator dan matikan Move Transform.

### Discover Waterfall (template "Discover Waterfall")
Lock → Focus ke `WaterfallFocus` → Particle System Play (percikan) → Audio Source **ChangeClip** (ganti ambience ke suara air, berjalan paralel) → Wait 2.5 s → Return → Unlock.

### Hidden Treasure (template "Hidden Treasure")
Set Active (munculkan peti) → Animator `Open` pada peti → suara jingle → Set Active (UI hadiah) → Unity Event (berikan item atau update quest). Biasanya dipakai dengan **Activate On = ManualOnly**, lalu `Activate()` dipanggil dari tombol interaksi.

---

## 7. Menghubungkan event

- **Dari tombol interaksi / script lain:** panggil `LevelEventTrigger.Activate()` atau `LevelEventSequence.Play()` lewat UnityEvent (mis. `InteractableObject.onInteracted`).
- **Event berantai:** event B diawali **Start Enabled** mati. Di event A tambahkan langkah *Custom/Unity Event* → `LevelEventTrigger.SetTriggerEnabled(true)` pada trigger B.
- **Potongan yang dipakai ulang:** buat satu objek berisi Sequence saja (tanpa trigger), lalu panggil dari banyak event dengan *Flow/Play Sequence*.
- Banyak trigger dalam satu scene berjalan **independen**; masing-masing punya data sendiri.

---

## 8. Debug dan masalah umum

| Gejala | Penyebab / solusi |
|---|---|
| Trigger tidak aktif | Lihat Console (`[LevelEventTrigger] ... ditolak: <alasan>`). Cek tag `Player`, Player Layers, collider *Is Trigger*, Once yang sudah terpakai, atau cooldown. |
| Monster tidak bergerak | Scene harus punya NavMesh aktif. Spawn/Prefab memberi warning jika tidak menemukan NavMesh. |
| Kamera tidak pindah | Priority Camera/Focus harus lebih tinggi dari kamera gameplay (10). Warning di Console menyebut kamera mana yang aktif. |
| Langkah dilewati | Kotak kuning di Inspector dan warning di Console menjelaskan field yang kosong atau parameter Animator yang tidak ada. |
| Event berhenti di tengah | Jika GameObject sequence dinonaktifkan atau dihapus, sequence dibatalkan, lalu kamera, kunci Player, dan hold musuh dipulihkan otomatis. |

Semua log diawali `[LevelEvent]` atau `[LevelEventTrigger]`, jadi mudah difilter di Console.

---

## 9. Untuk programmer: menambah langkah baru

Buat kelas `[Serializable]` turunan `LevelEventAction` dengan atribut `[LevelEventActionMenu]`. Kelas ini otomatis muncul di menu **+**, tanpa perlu mendaftarkannya di tempat lain.

```csharp
using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace Dreamrift.LevelEvents
{
    [Serializable]
    [LevelEventActionMenu("Quest/Complete Objective")]
    public class CompleteObjectiveAction : LevelEventAction
    {
        [Tooltip("ID objective yang diselesaikan.")]
        [SerializeField] private string objectiveId;

        public override IEnumerator Execute(LevelEventContext context)
        {
            if (string.IsNullOrEmpty(objectiveId))
            {
                context.Warn(this, "Objective ID kosong. Dilewati.");
                yield break;
            }

            // Panggil sistem quest di sini.
            context.Log(this, $"Objective '{objectiveId}' selesai.");
            // Untuk aksi yang butuh waktu: yield return context.Wait(detik);
        }

        public override void Validate(List<string> warnings)
        {
            if (string.IsNullOrEmpty(objectiveId)) warnings.Add("Objective ID belum diisi.");
        }

        public override string GetSummary() => objectiveId;
    }
}
```

Aturan:
- Gunakan `context.Wait(detik)` (bukan `WaitForSeconds`) agar mengikuti pengaturan *Use Unscaled Time*.
- Objek dari context: `context.Player`, `context.Trigger`, `context.LastSpawned`, `context.GetSpawned(id)`. Untuk target yang bisa dipilih designer, pakai field `LevelEventTarget`.
- Jika langkah mengubah state yang harus dikembalikan (kamera, input, AI), daftarkan pemulihannya lewat `context.AddCleanup(key, () => ...)`. Cleanup dijalankan saat sequence selesai, dibatalkan, error, atau objeknya dinonaktifkan.
- Exception di dalam langkah ditangkap sequence dan dicatat. Game tidak crash, tetapi tetap lebih baik `Warn` lalu `yield break`.
- **Jangan me-rename atau memindahkan namespace kelas langkah** yang sudah dipakai di scene: data `[SerializeReference]` akan hilang. Jika terpaksa, tambahkan `[UnityEngine.Scripting.APIUpdating.MovedFrom(...)]`.

**Musuh jenis baru:** implementasikan `ILevelEventEnemy` (`IsAlive`, `HoldForEvent(bool)`, `ForceChase(Transform, float)`) di script AI-nya. *Enemy/Control* otomatis memakainya. `EnemyAIController` sudah didukung lewat adapter.

**API dari script:** `LevelEventTrigger.Activate()`, `TryActivate(GameObject)`, `SetTriggerEnabled(bool)`, `ResetTrigger()`; `LevelEventSequence.Play()`, `TryPlay(context)`, `Stop()`, `State`, `IsRunning`, event `Started` / `Finished`.

---

## 10. Batasan

- Status **Once** tidak tersimpan saat scene di-reload atau game di-load; trigger akan aktif lagi. Belum terhubung ke sistem save.
- Tidak ada percabangan atau kondisi (if/else). Untuk logika bercabang, pakai Unity Event ke script, atau beberapa trigger yang saling mengaktifkan.
- Blend kamera berhenti saat `Time.timeScale = 0`, kecuali **Ignore Time Scale** di CinemachineBrain diaktifkan.
- Kunci Player tidak menangani Player mati atau respawn di tengah event (kontrol tetap dikembalikan saat sequence berakhir).
- Jika dua event memakai **CinemachineCamera atau musuh yang sama** secara bersamaan, event yang selesai lebih dulu akan mengembalikan priority kamera atau melepas Hold musuh tersebut. Kamera otomatis dan musuh hasil spawn tidak terpengaruh karena masing-masing milik event sendiri.
- Tombol UI mobile yang memanggil method serangan secara langsung (bukan lewat input) tidak ikut terkunci.
