BOOKMARK - taken 2026-11-27, before: health-bar white damage chip, Q ignite mode (power drain + left-click remap + ignite fx), right-click parry.

To restore:
 - Scripts: copy the text of each *.cs.txt back over the matching file in Assets/Scripts/
     PlayerController.cs.txt  -> Assets/Scripts/PlayerController.cs
     GameHUD.cs.txt           -> Assets/Scripts/GameHUD.cs
     PlayerAction.cs.txt      -> Assets/Scripts/PlayerAction.cs
     SpriteAnimator.cs.txt    -> Assets/Scripts/SpriteAnimator.cs
   (They are .txt on purpose so they are not compiled as duplicate classes.)
 - Scene: SampleScene_bookmark.unity is a full copy of Assets/Scenes/SampleScene.unity as it was.
   Open it and "Save As" SampleScene, or copy its contents over the original.
New files added by the changes (delete these when restoring): see the list in the chat reply (PlayerIgniteFx.cs).
