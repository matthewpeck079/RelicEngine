# Free or cheap motion-capture data and animation tools for a solo commercial game (as of December 2026)

Scope: what each source or tool gives (especially gun handling, locomotion and climbing), its format, skeleton, cost and account needs, and whether a shipped commercial game may use it. Shipping commercially is the deciding test. **NC** = non-commercial or research only, so it cannot be used in a shipped game.

Source quality: a ✅ marks a licence line read on a primary page (the vendor's own page, a README or a model card). ⚠️ marks a position known only from search-result snippets, forums or secondary articles. Pricing aggregators (toolradar, aisotools, itechguides, aitoolsatlas and similar) disagree with each other and are treated as weak evidence. The "DeepMotion Review 2027" page on wavespeed.ai carries a future-dated title and was not relied on.

## Mocap libraries and datasets: which allow commercial game use outside their engine?

### Takeaway
These are safe for a commercial game in a custom engine: Mixamo (royalty-free, but raw files can't be redistributed), Quaternius UAL 1 and 2 (CC0), Rokoko's free 263-asset pack, CMU (commercial products allowed but no resale of the data; snippet only), 100STYLE (CC BY 4.0, credit required) and MoCap Online packs (royalty-free Standard License, no redistribution, no AI training). These cannot be used: LaFAN1 (CC BY-NC-ND), Bandai Namco (CC BY-NC), AMASS and its derivatives such as HumanML3D (NC). Unconfirmed: Unreal Game Animation Sample (Fab licence; Epic's free content is generally barred from other engines), ActorCore (game use may need a specific licence) and Mesh2Motion (assets reportedly CC0). None of the free CC0 or free packs was confirmed to contain pistol or rifle aim, strafe or reload sets. Verified gun sets are paid (MoCap Online Rifle Pro and Pistol Pro).

### Cited Findings

**Comparison table: mocap libraries**

| Source | Offers (gun / locomotion / climb) | Format | Skeleton | Cost / account | Commercial game licence | Source |
|---|---|---|---|---|---|---|
| **Mixamo** (Adobe) | Large humanoid library. Gun-pack contents were not verified this session (see Gaps). | FBX (download) | Mixamo rig | Free, Adobe ID | ⚠️ Royalty-free for commercial use, video games named. Redistributing raw files as the product is not allowed. | [Adobe Mixamo FAQ (search snippet; page returned 403)](https://helpx.adobe.com/au/creative-cloud/faq/mixamo-faq.html); [Adobe community FAQ post (2022)](https://community.adobe.com/t5/mixamo-discussions/mixamo-faq-licensing-royalties-ownership-eula-and-tos/td-p/13234775) |
| **Quaternius Universal Animation Library (UAL 1)** | 120+ clips: "all the locomotion movements in different directions, combat and gun, emotes and much more". Listed: 8-direction locomotion, jog, sprint, push, crawl, swim, sit, deaths. Specific pistol/rifle aim, reload, strafe and climb clips are **not** listed. | FBX / GLB / .blend; root-motion and in-place versions | Universal humanoid rig ("ready for retargeting") | Standard part free; Pro/Source paid (pay-what-you-want on itch) or Patreon credits | ✅ CC0, "Free to use in personal, educational and commercial projects. (CC0 License)" | [Quaternius UAL](https://quaternius.com/packs/universalanimationlibrary.html); [itch.io](https://quaternius.itch.io/universal-animation-library) |
| **Quaternius UAL 2** (Jan 2026) | 130+ clips: melee and armed combos, **parkour**, farming, fishing, zombie locomotion. The page mentions no pistol, rifle, reload, strafe or ladder clips. | FBX / GLB / .blend; root-motion and in-place versions | Same universal rig | About 70% free; full Source is paid (or Patreon credits from $10/month) | ✅ CC0, "Free to use in personal, educational and commercial projects." | [Quaternius UAL2](https://quaternius.com/packs/universalanimationlibrary2.html); [Digital Production, Feb 2026](https://digitalproduction.com/2026/02/10/130-animations-one-rig-zero-drama/) |
| **Rokoko Motion Library: free pack** | 263 character animation assets; contents not listed on the page | Not stated on the page (Rokoko Studio exports FBX) | Rokoko / retargetable | Free; sign-up form (name, email, plus marketing opt-in) | ✅ "use in any animation, VFX, game, 3D project you want, including for commercial use." | [Rokoko free mocap assets](https://www.rokoko.com/ja/mocap/free-mocap-assets); [Rokoko pricing](https://rokoko.com/pricing/) |
| **Rokoko Motion Library: paid** | Marketplace assets | FBX via Studio | — | $3–$6 each (2020 figure, may be out of date) | Commercial use allowed per pricing page | [CG Channel, 2020](https://www.cgchannel.com/2020/03/get-150-free-mocap-moves-from-rokokos-motion-library); [Rokoko pricing](https://rokoko.com/pricing/) |
| **MoCap Online** | Free MoCap Animation Sampler Pack and a free sword pack (also on itch.io and Fab). These are released under the Standard License, which allows commercial use, "with no revenue cap for the free downloads". All packs ship as FBX, BIP, UE, Unity, Blender and iClone. Paid: **Rifle Pro** (390 clips: reload, weapon swap, diagonal strafes, stand/crouch). **Pistol Pro** (370+ clips: reload, swap, multi-direction locomotion, pistol up/down). Pistol Starter (stand/walk/jog/crouch/aim/shoot). | FBX, BIP, plus UE/Unity versions | Their own rig, retargetable | Free samples; paid packs (prices not captured) | ✅ Standard License: "You owe nothing to MoCap Online when your project ships" (within thresholds that aren't stated). You "cannot resell, give away, or redistribute the original animation files". AI training needs a separate "AI Usage Permit". | [MoCap Online licensing](https://mocaponline.com/blogs/mocap-news/legal-updates); [MoCap Online free animations](https://mocaponline.com/pages/free-animations); [free sample pack](https://mocaponline.com/pages/free-sample-pack); [itch.io demo](https://mocaponline.itch.io/mocap-online-demo); [Rifle Packs listing](https://superhivemarket.com/products/rifle-packs-mocap-animations); [Fab listing](https://www.fab.com/listings/41286088-8d77-4957-a035-d8c2988a6421) |
| **CMU Graphics Lab Mocap** | General human-motion library from the 2000s (clip count and categories not verified) | Community FBX and other conversions exist; original format not verified | CMU skeleton | Free, no account | ⚠️ "free for all uses"; "you may include this data in commercially-sold products, but you may not resell this data directly, even in converted form" (search snippet). Conversions carry their own labels: the 4TU FBX conversion is **CC BY-NC 4.0**, the HF conversion is CC BY 4.0. | [Papers with Code: CMU](https://paperswithcode.com/dataset/cmu-motion-capture); [4TU FBX conversion (CC BY-NC)](https://data.4tu.nl/datasets/0448aab2-3332-449f-a8e2-d208cb58c7df); [HF CMUMDB](https://huggingface.co/datasets/ckinpdx/CMUMDB) |
| **100STYLE** | Stylised locomotion in 100 styles (per the paper title) | Not verified | Not verified | Free (Zenodo) | ✅ CC BY 4.0. Credit is asked for in commercial use ("The 100STYLE Dataset - Ian Mason"). | [100STYLE site](https://ianxmason.github.io/100style); [Zenodo](https://zenodo.org/record/8127870) |
| **LaFAN1** (Ubisoft La Forge) | 77 sequences, 496,672 frames at 30 fps (about 4.6 h), 5 subjects | lafan1.zip via Git LFS (BVH per Reallusion forum thread title) | Ubisoft skeleton | Free | ❌ **NC**: CC BY-NC-ND 4.0, "© [2018] Ubisoft Entertainment" | [GitHub repo](https://github.com/ubisoft/ubisoft-laforge-animation-dataset); [Reallusion forum: "Ubisoft Laforge Animated BVH Dataset"](https://forum.reallusion.com/PrintTopic526087.aspx) |
| **Bandai Namco Research Motiondataset 1 & 2** | DS1: 17 content types (daily, fighting, dance), 15 styles. DS2: 10 content types, mostly locomotion and hand actions, 7 styles, 384,931 frames. | BVH | 3 professional actors | Free | ❌ **NC**: README lists CC BY-NC 4.0 for both. Automaton (2022) reported CC BY-NC-ND 4.0. Non-commercial either way. | [GitHub README](https://github.com/BandaiNamcoResearchInc/Bandai-Namco-Research-Motiondataset/blob/master/README.md); [Automaton 2022](https://automaton-media.com/en/news/20220430-12213/) |
| **AMASS** (and datasets built on it, such as HumanML3D) | Large mocap collection (unified body-model format) | Not verified | SMPL family | Free, registration | ❌ **NC**: "sole purpose of performing non-commercial scientific research, non-commercial education, or non-commercial artistic projects". Training networks for commercial purposes is also prohibited. | [AMASS licence](https://amass.is.tue.mpg.de/license.html) |
| **Truebones** | Paid FBX/BVH packs, such as the Creative Commons Mocap Pak ($20). Free-code promotions appear to have ended in Dec 2025. | BVH / FBX | Various | Gumroad | ⚠️ Not verified | [Truebones Gumroad](https://truebones.gumroad.com/p/new-truebones-motions-offer-the-a-i-mocap-pak-150-in-fbx-and-bvh-formats) |
| **Mesh2Motion** (open-source Mixamo alternative, web app) | Auto-rig plus a motion library (an HN comment says the motions come from Quaternius); human, spider, snake rigs | Not verified | Its own rigs | Free, web | ⚠️ Assets reportedly CC0, code MIT. Only secondary sources and a Gitee mirror; the official repo was not read. | [GameFromScratch](https://gamefromscratch.com/mesh2motion-free-open-source-animation-app/); [Gitee mirror](https://gitee.com/yanminchun/mesh2motion-app); [HN](https://news.ycombinator.com/item?id=45693325) |
| **ActorCore** (Reallusion) | Large paid mocap store plus free motions (sign-up) | FBX / iMotion | Reallusion CC rig, retargetable | Free motions need an account; paid per motion | ⚠️ Unconfirmed. "Free assets are licensed for commercial use" (CG Channel 2022). Forums say modified purchased motions may be used in games but not resold. One article says games/interactive use needs a "mass distribution licence", and forum posts disagree. | [CG Channel 2022](https://www.cgchannel.com/?p=121885); [Reallusion forum](https://forum.reallusion.com/541812/Forum20.aspx); [Reallusion forum: iMotion export](https://forum.reallusion.com/533334/Does-the-standard-license-allow-me-to-use-iMotion-files-in-other-programs) |
| **Unreal Game Animation Sample** (Epic) | Locomotion sample project (contents not verified this session) | UE project assets | UE5 mannequin | Free (Epic) | ⚠️ Unconfirmed. A forum reply says you are "not allowed to use Unreal Engine's source code or the free assets it provides in other engines". An Epic moderator says most Fab licences allow use outside UE, except legacy-marketplace and "Reference Only" licences. | [UE forum: use in a game](https://forums.unrealengine.com/t/can-i-modify-the-the-game-animation-sample-project-for-developing-a-game-and-publishing-it/2158207); [UE forum: Fab outside UE](https://forums.unrealengine.com/t/ability-to-use-purchased-items-outside-of-unreal-engine/2370367/2); [UE EULA](https://www.unrealengine.com/eula) |

Further detail:
- Mixamo: per the Adobe FAQ snippet, characters and animations "can be used royalty free for personal, commercial, and non-profit projects", including to "Create video games". It "is available free and does not require any additional purchases or subscriptions". An Adobe employee's FAQ post says "video games blueprints, templates, or asset packages for video game engines which redistribute character or animation raw files as the product are not allowed". Credit is not required. That post dates from 2022 and calls Mixamo a "limited duration technology preview"; a 2026 commenter asked whether it is still current, with no answer found. — [Adobe community FAQ](https://community.adobe.com/t5/mixamo-discussions/mixamo-faq-licensing-royalties-ownership-eula-and-tos/td-p/13234775); [Adobe helpx FAQ](https://helpx.adobe.com/au/creative-cloud/faq/mixamo-faq.html)
- Mixamo pistol clips behave differently from rifle ones and need manual work to mix with other sets (one user report). — [Adobe community: pistol walk and strafe](https://community.adobe.com/questions-696/pistol-walk-and-pistol-strafe-590020)
- The UE EULA says marketplace assets "are not Licensed Technology and are not licensed to you under the terms of this Agreement". They carry their own Fab licence. — [UE EULA](https://www.unrealengine.com/eula); [UE forum](https://forums.unrealengine.com/t/github-project-distribution-and-free-fab-assets/2665655)
- MoCap Online's Commercial License for projects above the Standard thresholds is handled case by case, and the thresholds are not published on that page. — [MoCap Online licensing](https://mocaponline.com/blogs/mocap-news/legal-updates)

### Inferences
- For this engine (raylib/C#, glTF/GLB pipeline), the cheapest legally clean base set is Quaternius UAL 1 and 2 (CC0, GLB, one rig) plus Mixamo, retargeted in Blender. Mixamo files must only ship baked into the game's own assets, never as loose FBX files the player can extract. A plain-file mod folder of raw Mixamo FBX would come close to "redistributing raw files".
- Gun handling (rifle/pistol aim, strafe, reload) is the weak spot among free sources. The only verified dedicated sets are paid MoCap Online packs. Mixamo is the likely free fallback, but its gun contents were not verified this session.
- Anything that comes through AMASS, SMPL, LaFAN1 or Bandai Namco is off-limits for a shipped game. That includes "free" BVH conversions on random sites.
- CMU is usable in a shipped game, but take it from the original source, not a conversion with an NC label such as the 4TU FBX set. Expect older, noisier data.

### Gaps
- Mixamo's current Terms (the helpx FAQ returned 403) were not read directly. Whether the 2022 "technology preview" FAQ still applies in late 2026 is unconfirmed. Mixamo's exact gun contents (rifle and pistol idle/aim/strafe/reload, climbing and ledge sets) were not verified from a source this session.
- The CMU licence wording comes from a search summary, not the CMU page itself (mocap.cs.cmu.edu was not fetched).
- Contents of the Rokoko free 263 pack (any guns or climbing) and its download format were not stated on the page.
- ActorCore's current licence text for game use of free motions, and whether an extra licence is still needed for games, are unconfirmed.
- The Fab licence type on the Unreal Game Animation Sample listing was not checked. Treat it as UE-only until confirmed.
- Mesh2Motion's official LICENSE files were not read.
- MoCap Online pack prices and Standard License revenue thresholds were not captured. The free sample pack's contents were not checked.
- Truebones' current licence terms were not found.

## AI text-to-motion: NVIDIA Kimodo, MotionGPT, MDM, MoMask and newer models — model licence, output licence, quality

### Takeaway
NVIDIA Kimodo (released April 2026) is the only text-to-motion model found whose weights are explicitly "ready for commercial use". Its code is Apache-2.0, and its SOMA and G1 checkpoints use the NVIDIA Open Model License. The SMPL-X checkpoint is R&D-only. It exports NPZ by default and BVH via `--bvh` (SOMA models only). FBX comes only from third-party tools, and every output needs retargeting onto the game rig. NVIDIA claims no ownership of outputs. The academic models (MDM, MoMask and others) have permissive code licences but are trained on AMASS/HumanML3D/SMPL, which are non-commercial. Treat them as research-only for a shipped game.

### Cited Findings

**Comparison table: text-to-motion**

| Model | Weights licence | Training data | Output | Requirements | Commercial game? | Source |
|---|---|---|---|---|---|---|
| **Kimodo SOMA-SEED v1.1 / SOMA-RP v1.1** (NVIDIA, Apr 10 2026) | ✅ NVIDIA Open Model License; "This model is ready for commercial use." | BONES-SEED (288 h public mocap, SOMA skeleton); RP models use Bones Rigplay (700 h, proprietary) | Root translation plus 30-joint rotations at 30 fps; default custom NPZ; **`--bvh` flag exports BVH (SOMA models only, full somaskel77 hierarchy)**; `kimodo_convert` converts NPZ to and from SOMA BVH. FBX only via third-party ComfyUI nodes. | About 17 GB VRAM, or under 3 GB with the text encoder on CPU; tested on RTX 3090/4090, A100 | **Likely yes**, subject to the Open Model License terms | [HF model card](https://huggingface.co/nvidia/Kimodo-SOMA-SEED-v1.1); [Kimodo README](https://raw.githubusercontent.com/nv-tlabs/kimodo/58e781898b3d7e328a676a75d3e338c45dce3ad9/README.md) |
| **Kimodo G1** (Unitree robot) | ✅ NVIDIA Open Model License, "ready for commercial use" | — | MuJoCo qpos CSV | Same | Robot skeleton; not useful for a human character | [HF G1 card](https://huggingface.co/nvidia/Kimodo-G1-RP-v1) |
| **Kimodo SMPL-X RP v1** | ❌ NVIDIA Internal Scientific Research and Development Model License | — | AMASS NPZ | Same | **NC** | [HF SMPLX card](https://huggingface.co/nvidia/Kimodo-SMPLX-RP-v1); [Kimodo README](https://raw.githubusercontent.com/nv-tlabs/kimodo/58e781898b3d7e328a676a75d3e338c45dce3ad9/README.md) |
| **MDM** (Motion Diffusion Model) | Code MIT | HumanML3D / AMASS (NC); depends on SMPL, SMPL-X, CLIP | NPY joint positions, SMPL params, OBJ meshes (no BVH) | GPU | ❌ Research-only in practice (data and body model are NC) | [MDM GitHub](https://github.com/GuyTevet/motion-diffusion-model); [AMASS licence](https://amass.is.tue.mpg.de/license.html) |
| **MoMask** (CVPR 2024) | Official repo licence not confirmed (an HF fork says MIT) | HumanML3D (FID 0.045) | SMPL-based | GPU | ❌ Research-only in practice | [momask-codes](https://github.com/EricGuo5513/momask-codes); [HF fork](https://huggingface.co/ZeyuLing/Motius-MoMask-HumanML3D) |

Further detail:
- Kimodo code: "This codebase is licensed under Apache-2.0", and "model checkpoints and data are licensed separately as indicated on the HuggingFace download pages." — [Kimodo project info](https://research.nvidia.com/labs/sil/projects/kimodo/docs/project_info.html)
- Kimodo's stated intended uses include "game or media animation". — [HF model card](https://huggingface.co/nvidia/Kimodo-SOMA-SEED-v1.1)
- The Kimodo README calls the training data a "commercially-friendly optical motion capture dataset". The text encoder is credited as LLM2Vec, and the docs do not mention Llama, gated access or a Hugging Face token. — [Kimodo README](https://raw.githubusercontent.com/nv-tlabs/kimodo/58e781898b3d7e328a676a75d3e338c45dce3ad9/README.md); [Kimodo quick start](https://research.nvidia.com/labs/sil/projects/kimodo/docs/getting_started/quick_start.html)
- Kimodo docs: "Use the --bvh flag to also export BVH (SOMA only)". `kimodo_convert` handles NPZ↔SOMA BVH, with an optional `--bvh_standard_tpose` rest pose. The BVH carries no character retargeting; retarget in a DCC tool or engine. FBX export exists only in community ComfyUI nodes (one retargets onto a Mixamo-rigged FBX; FBX needs the Autodesk Python SDK). — [Kimodo output formats](https://research.nvidia.com/labs/sil/projects/kimodo/docs/user_guide/output_formats.html); [Kimodo motion conversion](https://research.nvidia.com/labs/sil/projects/kimodo/docs/user_guide/motion_convert.html); [kimodo.exports.bvh source](https://research.nvidia.com/labs/sil/projects/kimodo/docs/_modules/kimodo/exports/bvh.html); [ComfyUI Kimodo Export FBX node](https://comfy.icu/node/Kimodo_ExportFBX)
- NVIDIA Open Model License on outputs (from a search summary of the licence text): NVIDIA "does not claim ownership to any outputs generated using the Models or Derivative Models", and the user is solely responsible for deciding whether using outputs is appropriate. It does not expressly grant the user ownership; the NVIDIA Community Model License is the one that does. Several versions exist (June 2024, Apr 2025, and a 2026-04-02 "Open Model Agreement"), so check which version the Kimodo card links. — [NVIDIA Open Model License](https://www.nvidia.com/en-us/agreements/enterprise-software/nvidia-open-model-license); [NVIDIA Open Model Agreement 2026-04-02](https://www.nvidia.com/content/dam/en-zz/Solutions/license-agreements/enterprise-services/nvidia-open-model-agreement-2026-04-02.pdf)
- BONES-SEED itself is gated on Hugging Face: you must accept the "BONES-SEED License" and send contact details. The press release calls it a "curated subset" with "expanded datasets available for commercial licensing". — [BONES-SEED on HF](https://huggingface.co/datasets/bones-studio/seed); [Robotics Tomorrow press release, Mar 2026](https://www.roboticstomorrow.com/news/2026/03/17/bones-studio-to-release-bones-seed-the-first-multimodal-motion-dataset-purpose-built-for-humanoid-robotics/26276/)
- MDM README: "our code depends on other libraries, including CLIP, SMPL, SMPL-X, PyTorch3D, and uses datasets that each have their own respective licenses that must also be followed." — [MDM GitHub](https://github.com/GuyTevet/motion-diffusion-model)
- AMASS licence prohibits use of the dataset "to train methods/algorithms/neural networks/etc. for commercial purposes". — [AMASS licence](https://amass.is.tue.mpg.de/license.html)
- Commercial text-to-motion services exist, such as DeepMotion SayMotion, but their licensing follows the paid-plan rules described in the next section. — [DeepMotion SayMotion pricing](https://deepmotion.com/pricing-saymotion)

### Inferences
- Kimodo on the SOMA skeleton is the realistic free AI option. It needs a SOMA-to-game-rig retarget and an NPZ-to-BVH or glTF converter, which can be written in the Blender pipeline the project already has. Running it with the text encoder on CPU fits under 3 GB VRAM, so it is feasible on a consumer GPU.
- Even with a commercial weights licence, the safest practice is to treat generated clips as raw material to clean up in Blender or Cascadeur, not as final assets.

### Gaps
- The full NVIDIA Open Model License text was not read directly; the outputs clause comes from a search summary. Its attribution or notice requirements and the exact version on the Kimodo card are unconfirmed.
- The text of the BONES-SEED License (gated) was not read. Whether it restricts downstream use of model outputs is unknown.
- Whether Kimodo's LLM2Vec encoder downloads a gated Llama base model that needs a Meta licence or HF token is not confirmed. The docs reviewed do not mention it.
- Not researched this session: MotionGPT, T2M-GPT, HY-Motion and other 2025–2026 models, plus the licences of HumanML3D itself and SMPL. Quality comparisons beyond MoMask's reported FID were not gathered.
- How well Kimodo handles gun-specific prompts (aiming a rifle, reloading a pistol) was not found. Its documented action coverage was not checked.

## Video-to-mocap: Rokoko Vision, DeepMotion, Move One / Move AI, Plask, RGB MoCap, FreeMoCap, QuickMagic

### Takeaway
Free tiers are small (roughly 30–60 seconds a month), and most are either explicitly non-commercial (DeepMotion) or unclear about commercial use of free output (Rokoko Vision, Move One, QuickMagic). Paid entry plans at about $9–$20 a month are the safe route for shipped content. FreeMoCap is fully free and open (AGPL-3.0 software). AGPL governs the software, not the motion you capture, so its output should be usable, but that is an inference.

### Cited Findings

**Comparison table: video-to-mocap**

| Tool | Free tier | Export | Paid entry | Commercial use of output | Source |
|---|---|---|---|---|---|
| **Rokoko Vision** (v3.0) | Single camera; about 30 s of AI processing a month per the product page (other sources say a 15 s per-clip limit) | FBX on the free tier; BVH is paid (2023 info) | Dual camera needs a paid plan (about $20/month) | ⚠️ Not explicit for free-tier Vision output. The pricing page's commercial wording refers to Motion Library animations. | [Rokoko Vision](https://rokoko.com/products/video); [Rokoko pricing](https://rokoko.com/pricing/); [CG Channel 2023](https://www.cgchannel.com/?p=149851); [80.lv](https://80.lv/articles/rokoko-video-is-rebranding-introducing-ai-dual-camera-mocap-solution) |
| **DeepMotion Animate 3D** | Freemium credits a month (60 s, or 60 credits at 20 s per clip, depending on source) | Not verified this session | About $9–$15/month (sources conflict) | ❌ Free tier is **NC**. Official FAQ: free credits "does not affect your commercial licensing. To have licensed animation, you must have a premium subscription plan." Terms also bar selling the motion as a stand-alone asset. | [DeepMotion credit FAQ](https://deepmotion.com/article/free-animation-credit-program-faq); [DeepMotion FAQ](https://deepmotion.com/faq); [Cinevva guide](https://app.cinevva.com/guides/ai-animation-generators-3d) |
| **Move One / Move AI** | 30 credits, one-time, non-expiring; up to 30 s videos | FBX, USD, Blender, MP4 (third-party review; 2023 launch coverage says FBX/USD) | Move One Starter $18/month + VAT with 60 credits (official help); other pages differ | ⚠️ Paid plans include "commercial use allowed". No clear statement for free-plan output. | [Move AI help: Move One pricing](https://help.move.ai/en/articles/8851451-move-one-pricing); [Move AI docs: plans & credits](https://docs.move.ai/knowledge/move-ai-pricing-plans-credits); [Creative Bloq 2023](https://www.creativebloq.com/news/move-one-ai-app-out-now) |
| **QuickMagic** | About 50 V-Coins a month (about 50 s), 30 s max per video, 100 MB import | FBX | About $9.90–$11.90/month (sources conflict) | ⚠️ No licence terms found | [iTechGuides pricing](https://www.itechguides.com/products/quickmagic/pricing/); [Dataconomy](https://dataconomy.com/tools/quickmagic/) |
| **Reallusion Video Mocap (iClone)**, built with QuickMagic | Pay-per-use | iClone pipeline | Pay per use | Not checked | [Digital Production, Nov 2025](https://digitalproduction.com/2025/11/03/video-mocap-reallusions-ai-gets-moving/) |
| **FreeMoCap** | Fully free, open source, local, multi-webcam | Not verified this session | — | ✅ Software is AGPL-3.0 ("licensed with the GNU Affero General Public License (v3)"); commercial alternatives on request | [FreeMoCap FAQ](https://freemocap.github.io/documentation/frequently-asked-questions-faq.html) |
| **Plask Motion** | Service renewed Nov 2023; the old version ended Jan 5 2024 | — | — | Status in 2025–2026 unknown | [Plask blog](https://plask.ai/blog/43) |

### Inferences
- For a solo dev who needs a few custom story-specific moves, the cheapest clean route is one month of a paid plan (Move One Starter, a Rokoko paid plan or DeepMotion paid), batch-processing everything, then cleaning up in Blender. Free-tier output from DeepMotion must not ship.
- FreeMoCap avoids licence risk entirely, since the AGPL covers the tool and not the motion it captures. It needs a multi-camera setup and more cleanup.

### Gaps
- Rokoko's Terms of Service on commercial use of free-tier Vision output were not read.
- QuickMagic's terms of service were not found.
- RGB MoCap was not researched. Plask's 2025–2026 status and terms were not found.
- DeepMotion's current live pricing page was not fetched (aggregators disagree).
- FreeMoCap's export formats were not verified this session.

## Animation tools: Cascadeur, Blender retargeting add-ons, MotionBuilder alternatives

### Takeaway
Cascadeur Free is **non-commercial** and exports only its own .casc format. A shipping game needs Indie at $19/month or about $96/year (under $100k revenue, includes FBX/DAE/USD/glTF export). Blender 5.0 has no confirmed native retargeting system (its notable 5.0 change is a built-in Copy Global Transform), so retargeting still relies on add-ons.

### Cited Findings

**Comparison table: tools**

| Tool | Cost | Export | Commercial use | Source |
|---|---|---|---|---|
| **Cascadeur Free** | $0 | CASC only; ".fbx and .dae are not available"; 300 frames / 120 joints per scene | ❌ "Only non-commercial use" | [Cascadeur plans](https://cascadeur.com/plans) |
| **Cascadeur Indie** | $19/month or $96/year (the page shows the annual price inconsistently; first-period discounts); annual includes a perpetual licence | CASC, FBX, DAE, USD, glTF, no listed limits | ✅ If gross revenue or funding is "less than $100k per year" | [Cascadeur plans](https://cascadeur.com/plans); [Cascadeur licensing FAQ](https://cascadeur.com/blog/general/cascadeurs-new-licensing-structure-comprehensive-faq) |
| **Cascadeur Pro** | $49/month or $396/year; 14-day trial | Same | ✅ "Commercial use with no limits" | [Cascadeur plans](https://cascadeur.com/plans) |
| **Blender 5.0 native** | Free | — | — | 5.0 release notes: "Copy Global Transform" is no longer an add-on but is built in; no native retargeter was found. [Blender 5.0 animation & rigging notes](https://developer.blender.org/docs/release_notes/5.0/animation_rigging/) |
| **Retarget** add-on (KBS-DEV) | Free on extensions.blender.org | — | — | Presets for Mixamo, Unreal, VRoid, MMD, Daz, Auto-Rig Pro; Blender 5.0+; v5.0.1 May 2026. [Blender Extensions: Retarget](https://extensions.blender.org/add-ons/retarget/) |
| **Bone Animation Copy Tool** | Free extension | — | — | Constraint-based retargeting. [Blender Extensions](https://extensions.blender.org/add-ons/bone-animation-copy-tool/) |
| **Mixaify** | Free, open source | — | — | Mixamo to Rigify, Blender 5 (may not work on 5.1). [GitHub](https://github.com/netherby/mixaify-retarget); [BlenderArtists](https://blenderartists.org/t/addon-mixaify-mixamo-to-rigify/1630129) |
| **Humanoid Remap Studio** | Extension | — | — | Needs Blender 5.1+. [Blender Extensions](https://extensions.blender.org/add-ons/humanoid-remap-studio/) |

Further detail:
- Cascadeur removed its 300-frame export limit for paid tiers in 2024.1. The free tier still lists 300 frames and 120 joints. — [Cascadeur licensing FAQ](https://cascadeur.com/blog/general/cascadeurs-new-licensing-structure-comprehensive-faq); [Cascadeur plans](https://cascadeur.com/plans)
- One aggregator reported a plan change on 2026-11-04 (Indie, Pro and Teams billed annually). This is unconfirmed and conflicts with the live page. — [toolradar](https://toolradar.com/tools/cascadeur/pricing)
- The Cascadeur plans page does not say which AI tools (AutoPosing, video mocap, AI inbetweening) are in which tier. — [Cascadeur plans](https://cascadeur.com/plans)

### Inferences
- For this project, the zero-cost pipeline is: Blender 5.x with a free retarget extension → retarget Mixamo, Quaternius, CMU or Kimodo clips onto the game rig → export GLB. Cascadeur Indie (about $96/year) is worth adding only if hand-keyed or physics-assisted polish is needed, such as climbing, ledge grabs or reload hand contacts.

### Gaps
- Not researched this session: the Rokoko Blender plugin (free retargeting), Auto-Rig Pro (paid, Remap module), Expy Kit, and MotionBuilder alternatives such as Cascadeur, Blender plus add-ons, or iClone. Their current prices and Blender 5.x compatibility are unverified.
- Which Cascadeur AI features are in Indie versus Pro was not established.
