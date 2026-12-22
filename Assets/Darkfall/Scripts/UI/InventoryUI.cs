using System;
using System.Collections.Generic;
using Darkfall.Core;
using Darkfall.Gameplay;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Darkfall.UI
{
    public enum InventoryDragArea { Backpack, Equipment, QuickSlot, Chest }

    public sealed class InventoryUI : MonoBehaviour
    {
        private static readonly string[] EquipmentNames =
            { "ГОЛОВА", "ОСНОВНАЯ\nРУКА", "БРОНЯ", "ВТОРАЯ\nРУКА", "АМУЛЕТ", "ПЕРЧАТКИ", "КОЛЬЦО I", "ПОЯС", "БОТИНКИ", "КОЛЬЦО II" };
        private static readonly string[] EmptySlotArt =
            { "helmet", "sword", "plate", "shield", "amulet", "gloves", "ring", "belt", "boots", "ring" };
        private static readonly string[] CharacterStatLabels =
            { "ЗДОРОВЬЕ", "УРОН", "ЗАЩИТА", "ШАНС КРИТА", "СОПР. ОГНЮ", "СОПР. ЛЬДУ" };

        public static InventoryUI Instance { get; private set; }
        private GameManager game;
        private Font font;
        private Font boldFont;
        private Font headingFont;
        private GameObject root;
        private RectTransform backpackGrid;
        private RectTransform equipmentGrid;
        private RectTransform quickGrid;
        private RectTransform chestGrid;
        private GameObject chestPanel;
        private GameObject detailsPanel;
        private Text details;
        private Image detailsIcon;
        private Image equipmentHero;
        private GameObject characterSummaryPanel;
        private Text characterSummaryHeader;
        private readonly Text[] characterStatValues = new Text[6];
        private Image characterHealthFill;
        private Text gold;
        private TreasureChest chest;
        private int selectedIndex = -1;
        private ItemInstance inspected, pendingDelete;
        private Text capacityLabel, actionLabel, deleteLabel;
        private Button actionButton, discardButton, takeAllButton;
        private ScrollRect descriptionScroll;
        private readonly List<InventorySlotInteraction> slots = new List<InventorySlotInteraction>();
        private GameObject deleteConfirmation;
        private GameObject contextLayer;
        private GameObject contextCard;
        private bool visible;
        private sealed class ContextCommand
        {
            public string label;
            public Action action;
            public ContextCommand(string value, Action callback) { label = value; action = callback; }
        }
        public bool IsOpen => visible;

        public void Initialize(GameManager manager, Font uiFont)
        {
            Instance = this;
            game = manager;
            font = uiFont;
            boldFont = Resources.Load<Font>("Fonts/PTSans-Bold");
            if (boldFont == null) boldFont = font;
            headingFont = boldFont;
            Build();
            root.SetActive(false);
        }

        private void Update()
        {
            if (game.Player != null && GameInput.InventoryPressed && (visible || !game.IsPaused)) { Toggle(); return; }
            if (!visible || deleteConfirmation.activeSelf || contextLayer.activeSelf || InventorySlotInteraction.IsDragging) return;
            int delta = Input.GetKeyDown(KeyCode.LeftArrow) ? -1 : Input.GetKeyDown(KeyCode.RightArrow) ? 1 :
                Input.GetKeyDown(KeyCode.UpArrow) ? -6 : Input.GetKeyDown(KeyCode.DownArrow) ? 6 : 0;
            if (delta != 0)
            {
                EventSystem.current?.SetSelectedGameObject(null);
                SelectBackpack(Mathf.Clamp(selectedIndex < 0 ? 0 : selectedIndex + delta, 0, InventorySystem.Capacity - 1));
            }
            int quick = GameInput.QuickSlotPressed;
            if (quick >= 0 && selectedIndex >= 0) AssignSelected(quick);
            if (Input.GetKeyDown(KeyCode.Return) && actionButton.interactable &&
                !Input.GetMouseButton(0))
                ActivateSelection();
        }

        public void Toggle()
        {
            SetVisible(!visible);
        }

        public void Close()
        {
            if (!visible) return;
            SetVisible(false);
        }

        public void OpenChest(TreasureChest target)
        {
            inspected = Array.Find(target.Items, item => item != null);
            chest = target;
            SetVisible(true);
        }

        private void SetVisible(bool value)
        {
            if (visible == value)
            {
                if (value) Refresh();
                return;
            }
            // A player can close the inventory while the pointer is still held. Standalone
            // builds do not always dispatch OnEndDrag when the whole panel is disabled.
            TreasureChest closingChest = null;
            if (!value)
            {
                InventorySlotInteraction.CancelActiveDrag();
                pendingDelete = null;
                deleteConfirmation.SetActive(false);
                closingChest = chest;
                chest = null;
            }
            visible = value;
            root.SetActive(value);
            if (!value && contextLayer != null) contextLayer.SetActive(false);
            game.PauseForModal(value);
            game.Audio.PlayEffect(value ? "Inventory_open" : "Inventory_close");
            if (value) Refresh();
            closingChest?.OnInventoryClosed();
        }

        public void Refresh()
        {
            if (!visible) return;
            // Rebuilding grids destroys the source slot. Remove its canvas-level preview first,
            // otherwise the preview survives and is rendered over the game forever.
            InventorySlotInteraction.CancelActiveDrag();
            slots.Clear();
            RebuildBackpack();
            RebuildEquipment();
            RebuildQuickSlots();
            chestPanel.SetActive(chest != null);
            characterSummaryPanel.SetActive(chest == null);
            if (chest != null)
            {
                RebuildChest();
                takeAllButton.interactable = Array.Exists(chest.Items, item => item != null);
            }
            SetArea(detailsPanel.GetComponent<RectTransform>(), new Vector2(.02f, .02f),
                new Vector2(.98f, chest != null ? .475f : .70f), Vector2.zero, Vector2.zero);
            float iconSize = chest == null ? 110 : 72;
            detailsIcon.rectTransform.sizeDelta = new Vector2(iconSize, iconSize);
            detailsIcon.rectTransform.anchoredPosition = new Vector2(0, -iconSize * .5f - 15);
            SetArea(descriptionScroll.viewport, Vector2.zero, Vector2.one,
                new Vector2(26, 22), new Vector2(-26, -iconSize - 25));
            equipmentHero.sprite = DirectionalSpriteAtlas.HeroPortrait(game.Player.Hero.heroClass);
            RefreshCharacterSummary();
            gold.text = $"ЗОЛОТО  {game.Gold}";
            int used = 0;
            foreach (var item in game.Inventory.Slots) if (item != null) used++;
            capacityLabel.text = $"РЮКЗАК    <color=#DBB16A>{used} / {InventorySystem.Capacity}</color>";
            if (inspected == null || (Array.IndexOf(game.Inventory.Slots, inspected) < 0 &&
                Array.IndexOf(game.Inventory.Equipment, inspected) < 0 &&
                (chest == null || Array.IndexOf(chest.Items, inspected) < 0)))
            {
                inspected = chest == null ? null : Array.Find(chest.Items, item => item != null);
                inspected ??= Array.Find(game.Inventory.Slots, item => item != null && !item.IsDungeonKey &&
                    game.Inventory.PreviewEquip(item, game.Player, out _, out _, out _));
                inspected ??= Array.Find(game.Inventory.Slots, item => item != null);
                inspected ??= Array.Find(game.Inventory.Equipment, item => item != null);
            }
            Inspect(inspected);
        }

        private void Inspect(ItemInstance item, int emptyCell = -1)
        {
            inspected = item;
            selectedIndex = item == null ? emptyCell : Array.IndexOf(game.Inventory.Slots, item);
            foreach (var slot in slots) slot.Highlight(item, selectedIndex);
            bool packed = item != null && selectedIndex >= 0;
            bool stored = item != null && chest != null && Array.IndexOf(chest.Items, item) >= 0;
            bool usable = item != null && (item.kind == ItemKind.Potion || item.kind == ItemKind.Scroll);
            bool canEquip = packed && game.Inventory.PreviewEquip(item, game.Player, out _, out _, out _);
            actionLabel.text = item == null ? "ВЫБЕРИТЕ ПРЕДМЕТ" : stored ? "ЗАБРАТЬ" :
                !packed ? "СНЯТЬ" : item.IsDungeonKey ? "КЛЮЧ ОТ ВРАТ" : usable ? "ИСПОЛЬЗОВАТЬ" :
                canEquip ? "НАДЕТЬ" : "НЕДОСТУПНО";
            actionButton.interactable = item != null && (!packed || (!item.IsDungeonKey && (usable || canEquip)));
            discardButton.interactable = packed && !item.IsDungeonKey;
            if (item == null) ShowEmptyDetails();
            else ShowDetails(item);
            descriptionScroll.StopMovement();
            details.rectTransform.anchoredPosition = Vector2.zero;
        }

        private void ActivateSelection()
        {
            if (inspected == null || !actionButton.interactable) return;
            int equipment = Array.IndexOf(game.Inventory.Equipment, inspected);
            if (equipment >= 0) { game.Inventory.Unequip(equipment); Refresh(); return; }
            if (chest != null && Array.IndexOf(chest.Items, inspected) >= 0)
            {
                chest.Take(Array.IndexOf(chest.Items, inspected));
                return;
            }
            ActivateBackpack(Array.IndexOf(game.Inventory.Slots, inspected));
        }

        private void RefreshCharacterSummary()
        {
            if (characterSummaryHeader == null || game?.Player == null) return;

            var player = game.Player;
            characterSummaryHeader.text = $"{player.Hero.displayName.ToUpperInvariant()}  ·  ИТОГОВЫЕ ПАРАМЕТРЫ";
            if (characterHealthFill != null)
                characterHealthFill.fillAmount = player.MaxHealth <= 0 ? 0 : player.Health / player.MaxHealth;

            var values = new[]
            {
                $"{player.Health:0} / {player.MaxHealth:0}",
                $"{player.Damage:0.#}",
                $"{player.Defense:0.#}",
                $"{player.CriticalChance * 100f:0}%",
                $"{player.FireResistance:0}%",
                $"{player.IceResistance:0}%"
            };
            var accents = new[] { "#D9654C", "#E8E3D6", "#BFC7CB", "#D7BC82", "#DD7A32", "#79A9C5" };

            for (var i = 0; i < characterStatValues.Length; i++)
            {
                if (characterStatValues[i] == null) continue;
                characterStatValues[i].text =
                    $"<size=10><color=#999990>{CharacterStatLabels[i]}</color></size>\n" +
                    $"<size=18><color={accents[i]}><b>{values[i]}</b></color></size>";
            }
        }

        private void RebuildBackpack()
        {
            Clear(backpackGrid);
            for (var i = 0; i < game.Inventory.Slots.Length; i++)
            {
                var index = i;
                var item = game.Inventory.Slots[i];
                var slot = CreateSlot(backpackGrid, item, item == null ? "" : Glyph(item.kind), item?.quantity ?? 0);
                if (item != null && !InventorySystem.IsClassCompatible(item, game.Player))
                    MarkUnavailable(slot, "ЧУЖОЙ\nКЛАСС");
                var interaction = slot.GetComponent<InventorySlotInteraction>();
                interaction.Configure(InventoryDragArea.Backpack, index, item,
                    () => SelectBackpack(index),
                    () => ActivateBackpack(index),
                    position => ShowContextMenu(InventoryDragArea.Backpack, index, item, position),
                    HandleDrop);
            }
        }

        private void RebuildEquipment()
        {
            Clear(equipmentGrid);
            var positions = new[]
            {
                new Vector2(0, 264), new Vector2(-190, 104), new Vector2(190, -20),
                new Vector2(190, 104), new Vector2(0, 154), new Vector2(-190, -20),
                new Vector2(-190, -144), new Vector2(-92, -294), new Vector2(92, -294),
                new Vector2(190, -144)
            };
            for (var i = 0; i < game.Inventory.Equipment.Length; i++)
            {
                var index = i;
                var item = game.Inventory.Equipment[i];
                var blocked = i == (int)EquipmentSlot.OffHand && game.Inventory.IsOffHandBlocked;
                var slot = CreateSlot(equipmentGrid, item, blocked ? "ЗАНЯТО\nДВУРУЧНЫМ" : item == null ? EquipmentNames[i] : Glyph(item.kind), 0, 86);
                SetRect(slot.GetComponent<RectTransform>(), new Vector2(.5f,.5f), new Vector2(.5f,.5f), new Vector2(78, 78), positions[i] * .88f);
                if (blocked) MarkUnavailable(slot, "");
                else if (item == null)
                {
                    var stamp = new GameObject("Slot engraving", typeof(RectTransform), typeof(Image)).GetComponent<Image>();
                    stamp.transform.SetParent(slot.transform, false);
                    stamp.sprite = ItemSpriteAtlas.Get(EmptySlotArt[i]);
                    stamp.preserveAspect = true;
                    stamp.raycastTarget = false;
                    stamp.color = new Color(.86f,.77f,.63f,.55f);
                    SetRect(stamp.rectTransform, Vector2.one * .5f, Vector2.one * .5f,
                        new Vector2(42,42), new Vector2(0,11));
                    var caption = slot.GetComponentInChildren<Text>();
                    caption.text = caption.text.Replace("ОСНОВНАЯ\nРУКА","ОРУЖИЕ").Replace("ВТОРАЯ\nРУКА","ВТОРАЯ");
                    caption.color = new Color(.76f,.69f,.57f);
                    caption.alignment = TextAnchor.MiddleCenter;
                    SetRect(caption.rectTransform, Vector2.one * .5f, Vector2.one * .5f,
                        new Vector2(74,18),new Vector2(0,-23));
                }
                slot.GetComponent<InventorySlotInteraction>().Configure(InventoryDragArea.Equipment, index, item,
                    () =>
                    {
                        Inspect(item);
                        if (index == (int)EquipmentSlot.OffHand && game.Inventory.IsOffHandBlocked)
                            details.text = "ВТОРАЯ РУКА\nЗаблокирована двуручным оружием.";
                        else if (game.Inventory.Equipment[index] == null) details.text = EquipmentNames[index] + "\nПустой слот экипировки";

                    },
                    () => { game.Inventory.Unequip(index); Refresh(); },
                    position => ShowContextMenu(InventoryDragArea.Equipment, index, item, position), HandleDrop);
            }
        }

        private void RebuildQuickSlots()
        {
            Clear(quickGrid);
            for (var i = 0; i < 3; i++)
            {
                var index = i;
                var baseId = game.Inventory.QuickSlots[i];
                var definition = string.IsNullOrEmpty(baseId) ? null : LegacyCatalog.Item(baseId);
                var count = string.IsNullOrEmpty(baseId) ? 0 : game.Inventory.Count(baseId);
                var item = FindBackpackItem(baseId);
                var label = definition == null ? "ПУСТО" : "";
                var slot = CreateSlot(quickGrid, item, label, count, 76);
                AddSlotKey(slot.transform, (i + 1).ToString());
                slot.GetComponent<InventorySlotInteraction>().Configure(InventoryDragArea.QuickSlot, index, item,
                    () => Inspect(item),
                    () => { game.Inventory.UseQuickSlot(index, game.Player); Refresh(); },
                    position => ShowContextMenu(InventoryDragArea.QuickSlot, index, item, position), HandleDrop);
            }
        }

        private void RebuildChest()
        {
            Clear(chestGrid);
            for (var i = 0; i < chest.Items.Length; i++)
            {
                var index = i;
                var item = chest.Items[i];
                var slot = CreateSlot(chestGrid, item, item == null ? "" : Glyph(item.kind), item?.quantity ?? 0);
                slot.GetComponent<InventorySlotInteraction>().Configure(InventoryDragArea.Chest, index, item,
                    () => Inspect(item),
                    () => { if (item != null) chest.Take(index); },
                    position => ShowContextMenu(InventoryDragArea.Chest, index, item, position), HandleDrop);
            }
        }

        private void SelectBackpack(int index)
        {
            Inspect(game.Inventory.Slots[index], index);
        }

        private void ActivateBackpack(int index)
        {
            if (index < 0 || index >= game.Inventory.Slots.Length || game.Inventory.Slots[index] == null) return;
            inspected = game.Inventory.Slots[index];
            game.Inventory.UseOrEquip(index, game.Player);
            Refresh();
        }

        private void AssignSelected(int quickIndex)
        {
            if (game.Inventory.AssignQuickSlot(selectedIndex, quickIndex)) Refresh();
        }

        private void HandleDrop(InventoryDragArea sourceArea, int sourceIndex, InventoryDragArea targetArea, int targetIndex)
        {
            var sourceItem = sourceArea switch
            {
                InventoryDragArea.Backpack => game.Inventory.Slots[sourceIndex],
                InventoryDragArea.Equipment => game.Inventory.Equipment[sourceIndex],
                InventoryDragArea.Chest => chest?.Items[sourceIndex],
                _ => inspected
            };
            var changed = false;
            if (sourceArea == InventoryDragArea.Backpack && targetArea == InventoryDragArea.Backpack)
            {
                game.Inventory.SwapBackpack(sourceIndex, targetIndex);
                selectedIndex = targetIndex;
                changed = true;
            }
            else if (sourceArea == InventoryDragArea.Backpack && targetArea == InventoryDragArea.Equipment)
                changed = game.Inventory.MoveBackpackToEquipment(sourceIndex, targetIndex, game.Player);
            else if (sourceArea == InventoryDragArea.Equipment && targetArea == InventoryDragArea.Backpack)
            {
                changed = game.Inventory.MoveEquipmentToBackpack(sourceIndex, targetIndex);
                if (changed) selectedIndex = targetIndex;
            }
            else if (sourceArea == InventoryDragArea.Equipment && targetArea == InventoryDragArea.Equipment)
                changed = game.Inventory.SwapEquipment(sourceIndex, targetIndex);
            else if (sourceArea == InventoryDragArea.Backpack && targetArea == InventoryDragArea.QuickSlot)
                changed = game.Inventory.AssignQuickSlot(sourceIndex, targetIndex);
            else if (sourceArea == InventoryDragArea.QuickSlot && targetArea == InventoryDragArea.QuickSlot)
            {
                game.Inventory.SwapQuickSlots(sourceIndex, targetIndex);
                changed = true;
            }
            else if (sourceArea == InventoryDragArea.Chest && targetArea == InventoryDragArea.Backpack && chest != null)
            {
                changed = chest.TakeTo(sourceIndex, targetIndex);
                if (changed) selectedIndex = targetIndex;
            }

            if (!changed)
            {
                if (sourceArea == InventoryDragArea.Backpack && targetArea == InventoryDragArea.Equipment)
                {
                    var source = game.Inventory.Slots[sourceIndex];
                    var reason = game.Inventory.GetEquipFailure(source, targetIndex, game.Player);
                    if (!string.IsNullOrEmpty(reason)) GameManager.Instance.ShowMessage(reason);
                    else GameManager.Instance.ShowMessage("Сюда нельзя поместить этот предмет");
                }
                else GameManager.Instance.ShowMessage("Сюда нельзя поместить этот предмет");
                return;
            }
            inspected = sourceItem;
            Refresh();
        }

        private void ShowContextMenu(InventoryDragArea area, int index, ItemInstance item, Vector2 screenPosition)
        {
            if (contextLayer == null || contextCard == null) return;
            Inspect(item);
            if (item != null && item.IsDungeonKey) return;
            var commands = new List<ContextCommand>();
            switch (area)
            {
                case InventoryDragArea.Backpack when item != null:
                    commands.Add(new ContextCommand(item.kind == ItemKind.Potion || item.kind == ItemKind.Scroll
                        ? "ИСПОЛЬЗОВАТЬ" : "НАДЕТЬ", () => ActivateBackpack(index)));
                    if (item.kind == ItemKind.Potion || item.kind == ItemKind.Scroll)
                    {
                        for (var quick = 0; quick < 3; quick++)
                        {
                            var target = quick;
                            commands.Add(new ContextCommand($"В БЫСТРЫЙ СЛОТ {quick + 1}", () =>
                            {
                                game.Inventory.AssignQuickSlot(index, target);
                                Refresh();
                            }));
                        }
                    }
                    commands.Add(new ContextCommand("ВЫБРОСИТЬ…", () => AskDelete(index)));
                    break;
                case InventoryDragArea.Equipment when item != null:
                    commands.Add(new ContextCommand("СНЯТЬ", () => { game.Inventory.Unequip(index); Refresh(); }));
                    break;
                case InventoryDragArea.QuickSlot:
                    if (item != null) commands.Add(new ContextCommand("ИСПОЛЬЗОВАТЬ", () =>
                    {
                        game.Inventory.UseQuickSlot(index, game.Player);
                        Refresh();
                    }));
                    commands.Add(new ContextCommand("ОЧИСТИТЬ СЛОТ", () => { game.Inventory.ClearQuickSlot(index); Refresh(); }));
                    break;
                case InventoryDragArea.Chest when item != null:
                    commands.Add(new ContextCommand("ЗАБРАТЬ", () => { chest?.Take(index); Refresh(); }));
                    break;
            }
            if (commands.Count == 0) return;

            Clear(contextCard.transform);
            var height = 16 + commands.Count * 68;
            SetRect(contextCard.GetComponent<RectTransform>(), new Vector2(.5f, .5f), new Vector2(.5f, .5f), new Vector2(250, height), Vector2.zero);
            for (var i = 0; i < commands.Count; i++)
            {
                var command = commands[i];
                var button = MakeButton(contextCard.transform, command.label, () =>
                {
                    contextLayer.SetActive(false);
                    command.action();
                });
                SetRect(button.GetComponent<RectTransform>(), new Vector2(.5f, 1), new Vector2(.5f, 1),
                    new Vector2(232, 62), new Vector2(0, -39 - i * 68));
            }

            var rootRect = (RectTransform)root.transform;
            RectTransformUtility.ScreenPointToLocalPointInRectangle(rootRect, screenPosition, null, out var local);
            var bounds = rootRect.rect;
            local.x = Mathf.Clamp(local.x, bounds.xMin + 135, bounds.xMax - 135);
            local.y = Mathf.Clamp(local.y, bounds.yMin + height * .5f + 10, bounds.yMax - height * .5f - 10);
            contextCard.GetComponent<RectTransform>().anchoredPosition = local;
            contextLayer.SetActive(true);
            contextLayer.transform.SetAsLastSibling();
        }

        private void AddSlotKey(Transform parent, string value)
        {
            var badge = Panel("Key Badge", parent, new Color(.08f, .07f, .055f, .96f));
            SetRect(badge.GetComponent<RectTransform>(), new Vector2(0, 1), new Vector2(0, 1), new Vector2(24, 22), new Vector2(14, -13));
            var text = AddText(badge.transform, value, 13, TextAnchor.MiddleCenter);
            text.font = boldFont;
            badge.transform.SetAsLastSibling();
        }

        private void AskDelete(int index)
        {
            if (index < 0 || index >= game.Inventory.Slots.Length || game.Inventory.Slots[index] == null) return;
            pendingDelete = game.Inventory.Slots[index];
            if (pendingDelete.IsDungeonKey) { pendingDelete = null; return; }
            deleteLabel.text = $"ВЫБРОСИТЬ «{pendingDelete.name}» ×{pendingDelete.quantity}?";
            deleteConfirmation.SetActive(true);
        }

        private void ConfirmDelete()
        {
            if (pendingDelete != null) game.Inventory.DeleteBackpack(Array.IndexOf(game.Inventory.Slots, pendingDelete));
            pendingDelete = null;
            selectedIndex = -1;
            deleteConfirmation.SetActive(false);
            details.text = "Предмет выброшен.";
            details.color = Color.white;
            Refresh();
        }

        private void ShowDetails(ItemInstance item)
        {
            if (item == null) return;
            var stats = "";
            var canEquip = game.Inventory.PreviewEquip(item, game.Player, out var slot, out var current, out var offHand);
            var compare = canEquip && (current != null || offHand != null);
            void Stat(string label, Func<ItemInstance, float> value, string suffix = "")
            {
                var bonus = value(item);
                var removed = (current == null ? 0f : value(current)) + (offHand == null ? 0f : value(offHand));
                if (Mathf.Abs(bonus) < .01f && Mathf.Abs(removed) < .01f) return;
                var delta = bonus - removed;
                stats += $"{label}  {bonus:0.#}{suffix}";
                if (compare && Mathf.Abs(delta) >= .01f)
                {
                    var color = delta > 0 ? "#93C797" : "#EF8978";
                    stats += $"  <color={color}>({delta:+0.#;-0.#;0}{suffix})</color>";
                }
                stats += "\n";
            }
            Stat("Урон", x => x.damage);
            Stat("Защита", x => x.defense);
            Stat("Здоровье", x => x.maxHp);
            Stat("Скорость", x => x.moveSpeed, "%");
            Stat("Скорость атаки", x => x.attackSpeed, "%");
            Stat("Крит", x => x.crit, "%");
            Stat("Радиус атаки", x => x.attackRadius);
            Stat("Огонь", x => x.fire);
            Stat("Лёд", x => x.ice);
            var comparison = compare ? "\n<color=#D7BC82>СМЕНА · " +
                EquipmentNames[slot].Replace('\n', ' ') + (offHand != null ? " И ВТОРАЯ РУКА" : "") + "</color>" : "";
            if (compare)
                comparison += "\nВместо «" + (current ?? offHand).name + "»" +
                    (current != null && offHand != null ? " и «" + offHand.name + "»" : "");
            var affixes = item.affixes == null || item.affixes.Length == 0 ? "" : "\n" + string.Join("\n", item.affixes);
            var rarityColor = ColorUtility.ToHtmlStringRGB(item.Color);
            var grip = InventorySystem.GripName(item);
            var classLine = "";
            if (!string.IsNullOrEmpty(item.requiredClass))
                classLine = InventorySystem.IsClassCompatible(item, game.Player)
                    ? $"\nКласс: {LocalizedClass(item.requiredClass)}"
                    : $"\n<color=#E45F55><b>НЕ ДЛЯ ВАШЕГО КЛАССА</b> · {LocalizedClass(item.requiredClass)}</color>";
            details.text = $"<size=25><color=#{rarityColor}><b>{item.name}</b></color></size>\n" +
                           $"Уровень {item.itemLevel}  •  {RarityName(item.rarity)}  •  {KindName(item.kind)}" +
                           (string.IsNullOrEmpty(grip) ? "" : $"  •  {grip}") + (string.IsNullOrWhiteSpace(item.description) ? "" : $"\n\n{item.description}") + classLine + comparison +
                           (string.IsNullOrEmpty(stats) ? "" : "\n\n<color=#D7BC82>ХАРАКТЕРИСТИКИ</color>\n" + stats.TrimEnd()) + affixes +
                           (item.quantity > 1 ? $"\nКоличество: {item.quantity}" : "");
            if (item.IsDungeonKey) details.text = $"<color=#D7BC82><b>{item.name}</b></color>\n\n{item.description}. Подойдите к двери и нажмите E.";
            details.color = new Color(.88f, .86f, .81f);
            if (detailsIcon != null)
            {
                detailsIcon.sprite = RuntimeItemIcons.Get(item);
                detailsIcon.color = Color.white;
                detailsIcon.gameObject.SetActive(true);
            }
        }

        private void ShowEmptyDetails()
        {
            details.text = "Выберите предмет.\n\nЛКМ — осмотреть\nДвойной клик — использовать\nПКМ — действия\nПеретаскивание — переместить";
            details.color = new Color(.62f, .60f, .56f);
            if (detailsIcon != null) detailsIcon.gameObject.SetActive(false);
        }

        private ItemInstance FindBackpackItem(string baseId)
        {
            if (string.IsNullOrEmpty(baseId)) return null;
            foreach (var item in game.Inventory.Slots) if (item != null && item.baseId == baseId) return item;
            return null;
        }

        private GameObject CreateSlot(Transform parent, ItemInstance item, string label, int quantity, float slotSize = 74)
        {
            var slot = Panel("Slot", parent, new Color(.035f, .045f, .075f, .98f));
            DarkFantasySkin.Apply(slot.GetComponent<Image>(), DarkFantasySkin.Slot,
                item == null ? new Color(.55f, .58f, .64f, .8f) : item.Color);
            var mark = Panel("Focus bar", slot.transform, DarkFantasySkin.Gold).GetComponent<Image>();
            mark.raycastTarget = false;
            SetArea(mark.rectTransform, Vector2.up, Vector2.one, new Vector2(10, -5), new Vector2(-10, -1));
            mark.enabled = false;
            var layout = slot.AddComponent<LayoutElement>();
            layout.preferredWidth = slotSize;
            layout.preferredHeight = slotSize;
            slots.Add(slot.AddComponent<InventorySlotInteraction>());
            slot.AddComponent<Button>().navigation = new Navigation { mode = Navigation.Mode.None };
            if (item != null && item.rarity != ItemRarity.Common)
            {
                var accent = Panel("Rarity", slot.transform, item.Color).GetComponent<Image>();
                accent.raycastTarget = false;
                SetRect(accent.rectTransform, new Vector2(.5f, 0), new Vector2(.5f, 0), new Vector2(27, 3), new Vector2(0, 5));
            }
            if (item != null)
            {
                var iconObject = new GameObject("Icon", typeof(RectTransform), typeof(Image));
                iconObject.transform.SetParent(slot.transform, false);
                var iconSize = slotSize - 18;
                SetRect(iconObject.GetComponent<RectTransform>(), new Vector2(.5f,.5f), new Vector2(.5f,.5f), new Vector2(iconSize, iconSize), new Vector2(0, 3));
                var image = iconObject.GetComponent<Image>();
                image.sprite = RuntimeItemIcons.Get(item);
                image.preserveAspect = true;
                image.raycastTarget = false;
            }
            var text = item == null ? label : quantity > 1 ? $"×{quantity}" : "";
            var labelText = AddText(slot.transform, text, item == null ? (slotSize >= 90 ? 13 : 12) : 16,
                item == null ? TextAnchor.MiddleCenter : TextAnchor.LowerRight);
            labelText.color = item == null ? new Color(.55f, .58f, .64f) : Color.white;
            return slot;
        }

        private void MarkUnavailable(GameObject slot, string badge)
        {
            var image = slot.GetComponent<Image>();
            if (image != null) image.color *= new Color(.52f, .42f, .42f, 1f);
            var outline = slot.GetComponent<Outline>();
            if (outline != null) outline.effectColor = new Color(.65f, .18f, .15f, .92f);
            if (string.IsNullOrEmpty(badge)) return;
            var warning = AddTextAt(slot.transform, badge, 9, new Vector2(0, -25), new Vector2(68, 28), TextAnchor.MiddleCenter);
            warning.color = new Color(1f, .45f, .38f, .95f);
            warning.font = boldFont;
        }

        private void Build()
        {
            root = Panel("Inventory Overlay", transform, new Color(.004f, .006f, .008f, .92f));
            root.AddComponent<SafeAreaFitter>();
            var window = Panel("Inventory Window", root.transform, Color.white);
            DarkFantasySkin.Apply(window.GetComponent<Image>(), DarkFantasySkin.Panel);
            SetArea(window.GetComponent<RectTransform>(), new Vector2(.025f, .035f), new Vector2(.975f, .965f), Vector2.zero, Vector2.zero);

            var header = Panel("Inventory Header", window.transform, Color.white);
            DarkFantasySkin.Apply(header.GetComponent<Image>(), DarkFantasySkin.Tooltip);
            SetArea(header.GetComponent<RectTransform>(), new Vector2(.012f, .895f), new Vector2(.988f, .985f), Vector2.zero, Vector2.zero);
            header.GetComponent<Image>().raycastTarget = false;
            var headerLine = Panel("Header Accent", header.transform, DarkFantasySkin.Gold);
            SetRect(headerLine.GetComponent<RectTransform>(), new Vector2(.5f, 0), new Vector2(.5f, 0), new Vector2(460, 2), new Vector2(0, 1));
            headerLine.GetComponent<Image>().raycastTarget = false;

            AddTextAt(header.transform, "ИНВЕНТАРЬ", 30, Vector2.zero, new Vector2(600, 46), TextAnchor.MiddleCenter);
            var goldBadge = Panel("Gold Counter", header.transform, Color.white);
            DarkFantasySkin.Apply(goldBadge.GetComponent<Image>(), DarkFantasySkin.Slot, DarkFantasySkin.Gold);
            var goldRect = goldBadge.GetComponent<RectTransform>();
            goldRect.pivot = new Vector2(1f, .5f);
            SetRect(goldRect, new Vector2(1, .5f), new Vector2(1, .5f),
                new Vector2(220, 46), new Vector2(-18, 0));
            gold = AddTextAt(goldBadge.transform, "", 19, Vector2.zero, new Vector2(204, 36), TextAnchor.MiddleCenter);
            gold.font = boldFont;
            gold.color = DarkFantasySkin.Gold;
            var goldOutline = gold.gameObject.AddComponent<Outline>();
            goldOutline.effectColor = new Color(.04f, .025f, .01f, .92f);
            goldOutline.effectDistance = new Vector2(1, -1);

            var equipmentPanel = Panel("Equipped Gear", window.transform, Color.white);
            DarkFantasySkin.Apply(equipmentPanel.GetComponent<Image>(), DarkFantasySkin.Tooltip);
            SetArea(equipmentPanel.GetComponent<RectTransform>(), new Vector2(.405f, .18f), new Vector2(.69f, .87f), Vector2.zero, Vector2.zero);
            AddTextAt(equipmentPanel.transform, "ЭКИПИРОВКА", 19, new Vector2(0, -27), new Vector2(320, 36), TextAnchor.MiddleCenter,
                new Vector2(.5f,1), new Vector2(.5f,1));
            equipmentHero = new GameObject("Hero Silhouette", typeof(RectTransform), typeof(Image)).GetComponent<Image>();
            equipmentHero.transform.SetParent(equipmentPanel.transform, false);
            equipmentHero.preserveAspect = true;
            equipmentHero.color = new Color(.94f, .91f, .84f, .92f);
            equipmentHero.raycastTarget = false;
            SetRect(equipmentHero.rectTransform, new Vector2(.5f,.5f), new Vector2(.5f,.5f), new Vector2(204, 298), new Vector2(0, -47));
            equipmentGrid = new GameObject("Equipment Slots", typeof(RectTransform)).GetComponent<RectTransform>();
            equipmentGrid.SetParent(equipmentPanel.transform, false);
            Stretch(equipmentGrid);

            var quickPanel = Panel("Quick Assignment", window.transform, Color.white);
            DarkFantasySkin.Apply(quickPanel.GetComponent<Image>(), DarkFantasySkin.Tooltip);
            SetArea(quickPanel.GetComponent<RectTransform>(), new Vector2(.405f, .07f), new Vector2(.69f, .16f), Vector2.zero, Vector2.zero);
            AddTextAt(quickPanel.transform, "БЫСТРЫЙ ДОСТУП", 15, new Vector2(-135, 0), new Vector2(180, 30), TextAnchor.MiddleLeft);
            quickGrid = MakeGrid(quickPanel.transform, new Vector2(96, 0), new Vector2(250, 76), 3, 76, 8);

            var backpackPanel = Panel("Backpack", window.transform, Color.white);
            DarkFantasySkin.Apply(backpackPanel.GetComponent<Image>(), DarkFantasySkin.Tooltip);
            SetArea(backpackPanel.GetComponent<RectTransform>(), new Vector2(.02f, .18f), new Vector2(.39f, .87f), Vector2.zero, Vector2.zero);
            capacityLabel = AddTextAt(backpackPanel.transform, "", 19, new Vector2(0, -27), new Vector2(460, 36), TextAnchor.MiddleCenter,
                new Vector2(.5f,1), new Vector2(.5f,1));
            backpackGrid = MakeGrid(backpackPanel.transform, new Vector2(0, -22), new Vector2(580, 616), 6, 80, 9);

            var actionPanel = Panel("Inventory Actions", window.transform, Color.white);
            DarkFantasySkin.Apply(actionPanel.GetComponent<Image>(), DarkFantasySkin.Tooltip);
            SetArea(actionPanel.GetComponent<RectTransform>(), new Vector2(.02f, .07f), new Vector2(.39f, .16f), Vector2.zero, Vector2.zero);
            var sort = MakeButton(actionPanel.transform, "СОРТИРОВАТЬ", () => { game.Inventory.SortBackpack(); Refresh(); });
            SetRect(sort.GetComponent<RectTransform>(), new Vector2(.5f,.5f), new Vector2(.5f,.5f), new Vector2(155, 76), new Vector2(-188, 0));
            var activate = MakeButton(actionPanel.transform, "НАДЕТЬ", ActivateSelection);
            actionButton = activate.GetComponent<Button>();
            actionLabel = activate.GetComponentInChildren<Text>();
            SetRect(activate.GetComponent<RectTransform>(), new Vector2(.5f,.5f), new Vector2(.5f,.5f), new Vector2(230, 76), new Vector2(5, 0));
            var delete = MakeButton(actionPanel.transform, "ВЫБРОСИТЬ", () => AskDelete(selectedIndex));
            discardButton = delete.GetComponent<Button>();
            SetRect(delete.GetComponent<RectTransform>(), new Vector2(.5f,.5f), new Vector2(.5f,.5f), new Vector2(145, 76), new Vector2(205, 0));

            var rightPanel = Panel("Inspection Column", window.transform, Color.clear);
            SetArea(rightPanel.GetComponent<RectTransform>(), new Vector2(.705f, .18f), new Vector2(.98f, .87f), Vector2.zero, Vector2.zero);
            rightPanel.GetComponent<Image>().raycastTarget = false;
            characterSummaryPanel = Panel("Character Summary", rightPanel.transform, Color.white);
            DarkFantasySkin.Apply(characterSummaryPanel.GetComponent<Image>(), DarkFantasySkin.Tooltip);
            SetArea(characterSummaryPanel.GetComponent<RectTransform>(), new Vector2(.02f, .72f), new Vector2(.98f, .98f), Vector2.zero, Vector2.zero);
            characterSummaryHeader = AddTextAt(characterSummaryPanel.transform, "", 15, new Vector2(0, -18), new Vector2(390, 28),
                TextAnchor.MiddleCenter, new Vector2(.5f, 1), new Vector2(.5f, 1));
            characterSummaryHeader.font = boldFont;
            for (var i = 0; i < CharacterStatLabels.Length; i++)
            {
                var tile = Panel("Stat " + CharacterStatLabels[i], characterSummaryPanel.transform, Color.white);
                DarkFantasySkin.Apply(tile.GetComponent<Image>(), DarkFantasySkin.Slot);
                var column = i % 3;
                var row = i / 3;
                SetRect(tile.GetComponent<RectTransform>(), new Vector2(.5f,.5f), new Vector2(.5f,.5f),
                    new Vector2(116, 54), new Vector2(-126 + column * 126, 18 - row * 62));
                characterStatValues[i] = AddText(tile.transform, CharacterStatLabels[i], 15, TextAnchor.MiddleCenter);
                characterStatValues[i].font = boldFont;
                if (i == 0)
                {
                    var track = Panel("Health Track", tile.transform, new Color(.035f, .03f, .028f, .95f));
                    SetRect(track.GetComponent<RectTransform>(), new Vector2(.5f, 0), new Vector2(.5f, 0), new Vector2(96, 4), new Vector2(0, 5));
                    track.GetComponent<Image>().raycastTarget = false;
                    characterHealthFill = Panel("Health Fill", track.transform, new Color(.82f, .18f, .12f, 1f)).GetComponent<Image>();
                    characterHealthFill.type = Image.Type.Filled;
                    characterHealthFill.fillMethod = Image.FillMethod.Horizontal;
                    characterHealthFill.raycastTarget = false;
                }
            }
            chestPanel = Panel("Chest", rightPanel.transform, Color.white);
            DarkFantasySkin.Apply(chestPanel.GetComponent<Image>(), DarkFantasySkin.Tooltip);
            SetArea(chestPanel.GetComponent<RectTransform>(), new Vector2(.02f, .5f), new Vector2(.98f, .98f), Vector2.zero, Vector2.zero);
            AddTextAt(chestPanel.transform, "СУНДУК", 20, new Vector2(-114, -43), new Vector2(164, 40), TextAnchor.MiddleCenter,
                new Vector2(.5f,1), new Vector2(.5f,1));
            var takeAll = MakeButton(chestPanel.transform, "ЗАБРАТЬ ВСЁ", () => chest?.TakeAll());
            takeAllButton = takeAll.GetComponent<Button>();
            SetRect(takeAll.GetComponent<RectTransform>(), new Vector2(.5f,1), new Vector2(.5f,1),
                new Vector2(196, 76), new Vector2(91, -43));
            chestGrid = MakeGrid(chestPanel.transform, new Vector2(0, -40), new Vector2(360, 240), 4, 76, 4);

            detailsPanel = Panel("Item Details", rightPanel.transform, Color.white);
            DarkFantasySkin.Apply(detailsPanel.GetComponent<Image>(), DarkFantasySkin.Tooltip);
            SetArea(detailsPanel.GetComponent<RectTransform>(), new Vector2(.02f, .02f), new Vector2(.98f, .98f), Vector2.zero, Vector2.zero);
            detailsIcon = new GameObject("Selected Item", typeof(RectTransform), typeof(Image)).GetComponent<Image>();
            detailsIcon.transform.SetParent(detailsPanel.transform, false);
            detailsIcon.preserveAspect = true;
            detailsIcon.raycastTarget = false;
            detailsIcon.gameObject.SetActive(false);
            SetRect(detailsIcon.rectTransform, new Vector2(.5f,1), new Vector2(.5f,1), new Vector2(132, 132), new Vector2(0, -88));
            var view = Panel("Description viewport", detailsPanel.transform, Color.clear);
            view.AddComponent<RectMask2D>();
            descriptionScroll = view.AddComponent<ScrollRect>();
            descriptionScroll.viewport = (RectTransform)view.transform;
            descriptionScroll.horizontal = false;
            descriptionScroll.movementType = ScrollRect.MovementType.Clamped;
            descriptionScroll.scrollSensitivity = 28;
            details = AddText(view.transform, "", 20, TextAnchor.UpperLeft);
            details.verticalOverflow = VerticalWrapMode.Overflow;
            details.rectTransform.pivot = new Vector2(.5f, 1);
            SetArea(details.rectTransform, Vector2.up, Vector2.one, Vector2.zero, Vector2.zero);
            details.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            descriptionScroll.content = details.rectTransform;
            AddTextAt(header.transform, Application.isMobilePlatform ? "ДВА КАСАНИЯ   ·   ДЕЙСТВИЕ" :
                "СТРЕЛКИ  ·  ВЫБОР      ENTER  ·  ДЕЙСТВИЕ      1–3  ·  ПРИВЯЗАТЬ", 16,
                new Vector2(322, 0), new Vector2(596, 44), TextAnchor.MiddleLeft, Vector2.up * .5f, Vector2.up * .5f)
                .color = new Color(.8f, .71f, .55f);
            var close = MakeButton(window.transform, "ЗАКРЫТЬ  [I / TAB]", Toggle);
            SetRect(close.GetComponent<RectTransform>(), new Vector2(.8425f,.115f), new Vector2(.8425f,.115f), new Vector2(312, 76), Vector2.zero);

            contextLayer = Panel("Context Layer", root.transform, new Color(0, 0, 0, .01f));
            contextLayer.AddComponent<Button>().onClick.AddListener(() => contextLayer.SetActive(false));
            contextCard = Panel("Context Menu", contextLayer.transform, new Color(.02f, .02f, .019f, .995f));
            DarkFantasySkin.Apply(contextCard.GetComponent<Image>(), DarkFantasySkin.Tooltip, new Color(.88f, .58f, .2f));
            contextCard.AddComponent<CanvasGroup>().blocksRaycasts = true;
            contextLayer.SetActive(false);

            deleteConfirmation = Panel("Delete Confirmation", root.transform, new Color(0, 0, 0, .78f));
            var confirmCard = Panel("Confirm Card", deleteConfirmation.transform, new Color(.08f, .025f, .035f, .99f));
            DarkFantasySkin.Apply(confirmCard.GetComponent<Image>(), DarkFantasySkin.Panel, new Color(1f, .45f, .45f));
            SetRect(confirmCard.GetComponent<RectTransform>(), new Vector2(.5f,.5f), new Vector2(.5f,.5f), new Vector2(600, 300), Vector2.zero);
            deleteLabel = AddTextAt(confirmCard.transform, "", 24, new Vector2(0, 71), new Vector2(530, 115), TextAnchor.MiddleCenter);
            var yes = MakeButton(confirmCard.transform, "ВЫБРОСИТЬ", ConfirmDelete);
            SetRect(yes.GetComponent<RectTransform>(), new Vector2(.5f,.5f), new Vector2(.5f,.5f), new Vector2(220, 62), new Vector2(-125, -60));
            var no = MakeButton(confirmCard.transform, "ОТМЕНА", () => { pendingDelete = null; deleteConfirmation.SetActive(false); });
            SetRect(no.GetComponent<RectTransform>(), new Vector2(.5f,.5f), new Vector2(.5f,.5f), new Vector2(220, 62), new Vector2(125, -60));
            deleteConfirmation.SetActive(false);
        }

        private RectTransform MakeGrid(Transform parent, Vector2 pos, Vector2 size, int columns, float cell, float spacing = 8)
        {
            var go = new GameObject("Grid", typeof(RectTransform), typeof(GridLayoutGroup));
            go.transform.SetParent(parent, false);
            SetRect(go.GetComponent<RectTransform>(), new Vector2(.5f,.5f), new Vector2(.5f,.5f), size, pos);
            var grid = go.GetComponent<GridLayoutGroup>();
            grid.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
            grid.constraintCount = columns;
            grid.cellSize = new Vector2(cell, cell);
            grid.spacing = new Vector2(spacing, spacing);
            grid.childAlignment = TextAnchor.UpperCenter;
            return go.GetComponent<RectTransform>();
        }

        private GameObject MakeButton(Transform parent, string label, UnityEngine.Events.UnityAction action)
        {
            var go = Panel(label, parent, new Color(.1f, .25f, .36f, 1));
            DarkFantasySkin.Apply(go.GetComponent<Image>(), DarkFantasySkin.Button);
            var button = go.AddComponent<Button>();
            button.navigation = new Navigation { mode = Navigation.Mode.None };
            button.onClick.AddListener(action);
            go.AddComponent<UIHoverFeedback>();
            var colors = button.colors;
            colors.normalColor = Color.white;
            colors.highlightedColor = new Color(1.18f, 1.1f, .94f, 1f);
            colors.pressedColor = new Color(.7f, .59f, .43f, 1f);
            colors.selectedColor = colors.highlightedColor;
            colors.fadeDuration = .08f;
            button.colors = colors;
            var labelText = AddText(go.transform, label, 17, TextAnchor.MiddleCenter);
            labelText.font = boldFont;
            labelText.fontStyle = FontStyle.Normal;
            return go;
        }

        private GameObject Panel(string name, Transform parent, Color color)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image));
            go.transform.SetParent(parent, false);
            Stretch(go.GetComponent<RectTransform>());
            go.GetComponent<Image>().color = color;
            return go;
        }

        private Text AddText(Transform parent, string value, int size, TextAnchor anchor)
        {
            var go = new GameObject("Text", typeof(RectTransform), typeof(Text));
            go.transform.SetParent(parent, false);
            Stretch(go.GetComponent<RectTransform>());
            var text = go.GetComponent<Text>();
            text.font = size >= 24 ? headingFont : font;
            text.text = value;
            text.fontSize = size;
            text.color = DarkFantasySkin.Text;
            text.alignment = anchor;
            text.fontStyle = size >= 24 ? FontStyle.Bold : FontStyle.Normal;
            text.resizeTextForBestFit = false;
            text.horizontalOverflow = HorizontalWrapMode.Wrap;
            text.verticalOverflow = VerticalWrapMode.Truncate;
            text.lineSpacing = 1f;
            text.raycastTarget = false;
            return text;
        }

        private Text AddTextAt(Transform parent, string value, int size, Vector2 pos, Vector2 dimensions, TextAnchor anchor)
        {
            var text = AddText(parent, value, size, anchor);
            SetRect(text.rectTransform, new Vector2(.5f,.5f), new Vector2(.5f,.5f), dimensions, pos);
            return text;
        }

        private Text AddTextAt(Transform parent, string value, int size, Vector2 pos, Vector2 dimensions,
            TextAnchor anchor, Vector2 anchorMin, Vector2 anchorMax)
        {
            var text = AddText(parent, value, size, anchor);
            SetRect(text.rectTransform, anchorMin, anchorMax, dimensions, pos);
            return text;
        }

        private static void Clear(Transform root)
        {
            for (var i = root.childCount - 1; i >= 0; i--)
            {
                var child = root.GetChild(i).gameObject;
                // Destroy is deferred in a player. Disable first so GridLayoutGroup does not
                // position freshly rebuilt slots after a full set of soon-to-be-destroyed ones.
                child.SetActive(false);
                Destroy(child);
            }
        }

        private static string Glyph(ItemKind kind) => kind switch
        {
            ItemKind.Weapon => "⚔", ItemKind.Shield => "◈", ItemKind.Armor => "◆",
            ItemKind.Head => "⌂", ItemKind.Gloves => "✋", ItemKind.Belt => "═",
            ItemKind.Boots => "∩", ItemKind.Accessory => "✦", ItemKind.Amulet => "✦", ItemKind.Ring => "◌",
            ItemKind.Focus => "▣", ItemKind.Scroll => "▧",
            ItemKind.Potion => "♥", ItemKind.Gold => "●", _ => "?"
        };

        private static string RarityName(ItemRarity rarity) => rarity switch
        {
            ItemRarity.Rare => "Редкий", ItemRarity.Epic => "Эпический",
            ItemRarity.Legendary => "Легендарный", _ => "Обычный"
        };

        private static string KindName(ItemKind kind) => kind switch
        {
            ItemKind.Weapon => "Оружие", ItemKind.Shield => "Щит", ItemKind.Armor => "Броня",
            ItemKind.Head => "Головной убор", ItemKind.Gloves => "Перчатки", ItemKind.Belt => "Пояс",
            ItemKind.Boots => "Ботинки", ItemKind.Accessory => "Украшение", ItemKind.Amulet => "Амулет",
            ItemKind.Ring => "Кольцо", ItemKind.Focus => "Магический фокус", ItemKind.Scroll => "Свиток",
            ItemKind.Potion => "Зелье", ItemKind.Gold => "Золото", _ => kind.ToString()
        };

        private static string LocalizedClass(string value) => value?.ToLowerInvariant() switch
        {
            "mage" => "Маг", "warrior" => "Воин", "rogue" => "Разбойник", _ => value
        };

        private static void Stretch(RectTransform rect)
        {
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
        }

        private static void SetRect(RectTransform rect, Vector2 min, Vector2 max, Vector2 size, Vector2 pos)
        {
            rect.anchorMin = min;
            rect.anchorMax = max;
            rect.sizeDelta = size;
            rect.anchoredPosition = pos;
        }

        private static void SetArea(RectTransform rect, Vector2 min, Vector2 max, Vector2 offsetMin, Vector2 offsetMax)
        {
            rect.anchorMin = min;
            rect.anchorMax = max;
            rect.offsetMin = offsetMin;
            rect.offsetMax = offsetMax;
        }
    }

    public sealed class InventorySlotInteraction : MonoBehaviour, IPointerClickHandler, IBeginDragHandler,
        IDragHandler, IEndDragHandler, IDropHandler, IPointerEnterHandler, IPointerExitHandler
    {
        private static InventorySlotInteraction activeDrag;
        private InventoryDragArea area;
        private int index;
        private ItemInstance item;
        private Action click;
        private Action doubleClick;
        private Action<Vector2> contextClick;
        private Action<InventoryDragArea, int, InventoryDragArea, int> drop;
        private CanvasGroup canvasGroup;
        private GameObject dragGhost;
        private Outline outline;
        private Color defaultOutline;
        private bool dragging;

        public static bool IsDragging => activeDrag != null;

        public void Highlight(ItemInstance selection, int cell)
        {
            if (outline == null) return;
            bool selected = area == InventoryDragArea.Backpack ? index == cell :
                area != InventoryDragArea.QuickSlot && item != null && item == selection;
            var mark = transform.Find("Focus bar");
            if (mark != null) mark.GetComponent<Image>().enabled = selected;
            defaultOutline = selected ? new Color(.92f, .63f, .22f) : Color.clear;
            outline.effectColor = defaultOutline;
            outline.effectDistance = new Vector2(2, -2);
        }

        public static void CancelActiveDrag()
        {
            if (activeDrag == null) return;
            var source = activeDrag;
            activeDrag = null;
            source.CleanupDragVisuals();
            source.dragging = false;
        }

        public void Configure(InventoryDragArea slotArea, int slotIndex, ItemInstance slotItem,
            Action onClick, Action onDoubleClick, Action<Vector2> onContextClick,
            Action<InventoryDragArea, int, InventoryDragArea, int> onDrop)
        {
            area = slotArea;
            index = slotIndex;
            item = slotItem;
            click = onClick;
            doubleClick = onDoubleClick;
            contextClick = onContextClick;
            drop = onDrop;
            canvasGroup = GetComponent<CanvasGroup>() ?? gameObject.AddComponent<CanvasGroup>();
            outline = GetComponent<Outline>();
            if (outline != null) defaultOutline = outline.effectColor;
        }

        public void OnPointerClick(PointerEventData eventData)
        {
            if (dragging) return;
            if (eventData.button == PointerEventData.InputButton.Right) { contextClick?.Invoke(eventData.position); return; }
            if (eventData.clickCount >= 2) doubleClick?.Invoke();
            else click?.Invoke();
        }

        public void OnBeginDrag(PointerEventData eventData)
        {
            if (item == null || eventData.button != PointerEventData.InputButton.Left) return;
            // Pointer cancellation/focus loss can omit OnEndDrag in a standalone player.
            // Never allow a previous canvas-level preview to survive into the next operation.
            CancelActiveDrag();
            if (canvasGroup == null) canvasGroup = GetComponent<CanvasGroup>() ?? gameObject.AddComponent<CanvasGroup>();
            dragging = true;
            activeDrag = this;
            canvasGroup.alpha = .45f;
            canvasGroup.blocksRaycasts = false;
            var canvas = GetComponentInParent<Canvas>();
            if (canvas == null)
            {
                CancelActiveDrag();
                return;
            }
            dragGhost = new GameObject("Dragged Item", typeof(RectTransform), typeof(Image), typeof(CanvasGroup));
            dragGhost.transform.SetParent(canvas.transform, false);
            var image = dragGhost.GetComponent<Image>();
            image.sprite = RuntimeItemIcons.Get(item);
            image.preserveAspect = true;
            image.raycastTarget = false;
            var group = dragGhost.GetComponent<CanvasGroup>();
            group.alpha = .92f;
            group.blocksRaycasts = false;
            var rect = dragGhost.GetComponent<RectTransform>();
            rect.sizeDelta = new Vector2(72, 72);
            rect.position = eventData.position;
            dragGhost.transform.SetAsLastSibling();
        }

        public void OnDrag(PointerEventData eventData)
        {
            if (dragGhost != null) dragGhost.GetComponent<RectTransform>().position = eventData.position;
        }

        public void OnEndDrag(PointerEventData eventData)
        {
            if (activeDrag == this) activeDrag = null;
            CleanupDragVisuals();
            // Suppress the click Unity can emit immediately after ending a drag.
            StartCoroutine(ResetDragging());
        }

        public void OnDrop(PointerEventData eventData)
        {
            if (activeDrag == null || activeDrag == this) return;
            // HandleDrop refreshes every inventory grid and destroys the dragged source slot.
            // Capture the operation and remove the ghost before that rebuild occurs.
            var sourceArea = activeDrag.area;
            var sourceIndex = activeDrag.index;
            CancelActiveDrag();
            drop?.Invoke(sourceArea, sourceIndex, area, index);
        }

        private void OnDisable()
        {
            if (activeDrag == this) CancelActiveDrag();
            else CleanupDragVisuals();
        }

        private void OnDestroy()
        {
            if (activeDrag == this) activeDrag = null;
            CleanupDragVisuals();
        }

        private void CleanupDragVisuals()
        {
            if (canvasGroup == null) canvasGroup = GetComponent<CanvasGroup>();
            if (canvasGroup != null)
            {
                canvasGroup.alpha = 1f;
                canvasGroup.blocksRaycasts = true;
            }
            if (dragGhost != null)
            {
                // Hide immediately; Destroy is deferred until the end of the frame.
                dragGhost.SetActive(false);
                Destroy(dragGhost);
            }
            dragGhost = null;
        }

        public void OnPointerEnter(PointerEventData eventData)
        {
            if (activeDrag == null || outline == null) return;
            outline.effectColor = new Color(.95f, .62f, .2f, 1f);
            outline.effectDistance = new Vector2(2f, -2f);
        }

        public void OnPointerExit(PointerEventData eventData)
        {
            if (outline == null) return;
            outline.effectColor = defaultOutline;
            outline.effectDistance = new Vector2(2f, -2f);
        }

        private System.Collections.IEnumerator ResetDragging()
        {
            yield return null;
            dragging = false;
        }
    }
}
