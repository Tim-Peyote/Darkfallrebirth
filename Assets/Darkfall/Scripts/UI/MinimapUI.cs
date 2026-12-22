using Darkfall.Core;
using Darkfall.Gameplay;
using Darkfall.World;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;

namespace Darkfall.UI
{
    public sealed class MinimapUI : MonoBehaviour
    {
        private GameManager game;
        private RawImage target, atlas;
        private DungeonData drawn;
        private int left, right, bottom, top;
        private Texture2D texture;
        private int width;
        private int height;
        private const int CellScale = 3;
        private int textureSize;
        private Color32[] colors;
        private float nextRefresh;
        private Text guidance;
        private Vector2Int? pin;
        private static readonly Color32 PinColor = new Color32(114, 195, 255, 255);

        public void Initialize(GameManager manager, RawImage image, RawImage fullMap, Text help)
        {
            game = manager;
            target = image;
            atlas = fullMap;
            guidance = help;
            var click = new EventTrigger.Entry { eventID = EventTriggerType.PointerClick };
            click.callback.AddListener(data => OnChartClick((PointerEventData)data));
            atlas.gameObject.AddComponent<EventTrigger>().triggers.Add(click);
        }

        public void ClearPin()
        {
            pin = null;
            RefreshMap();
        }

        private void OnChartClick(PointerEventData pointer)
        {
            if (pointer.button == PointerEventData.InputButton.Right) { ClearPin(); return; }
            if (pointer.button != PointerEventData.InputButton.Left || drawn != game.Dungeon) return;
            var rect = atlas.rectTransform;
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(rect, pointer.position,
                pointer.pressEventCamera, out var local)) return;
            var uv = Rect.NormalizedToPoint(atlas.uvRect, Rect.PointToNormalized(rect.rect, local));
            var cell = Unproject(uv * textureSize, width, height);
            if (!TryPin(cell)) guidance.text = "Отметьте доступную клетку в исследованной части этажа";
        }

        public bool TryPin(Vector2Int cell)
        {
            if (drawn == null || !drawn.IsFloor(cell.x, cell.y) ||
                (!drawn.MapSurveyed && !drawn.IsExplored(cell.x, cell.y)) ||
                !drawn.CanOccupy(drawn.CellCenter(cell), .15f)) return false;
            pin = cell;
            RefreshMap();
            return true;
        }

        public static Vector2Int Unproject(Vector2 pixel, int w, int h)
        {
            float difference = pixel.x / CellScale - h;
            float sum = w + h - 1 - pixel.y / CellScale;
            return Vector2Int.RoundToInt(new Vector2(sum + difference, sum - difference) * .5f);
        }

        private void Update()
        {
            if (game?.Dungeon == null || game.Player == null) return;
            if (drawn == game.Dungeon && (game.IsPaused || Time.unscaledTime < nextRefresh)) return;
            RefreshMap();
        }

        public void RefreshMap()
        {
            if (drawn != game.Dungeon) pin = null;
            drawn = game.Dungeon;
            nextRefresh = Time.unscaledTime + .15f;
            if (texture == null || width != game.Dungeon.Width || height != game.Dungeon.Height) Rebuild();
            Draw();
        }

        private void Rebuild()
        {
            if (texture != null) Destroy(texture);
            width = game.Dungeon.Width;
            height = game.Dungeon.Height;
            textureSize = (width + height + 1) * CellScale;
            texture = new Texture2D(textureSize, textureSize, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp
            };
            colors = new Color32[textureSize * textureSize];
            target.texture = atlas.texture = texture;
        }

        private void Draw()
        {
            left = bottom = textureSize;
            right = top = 0;
            var unknown = new Color32(6, 6, 7, 255);
            var exploredFloor = new Color32(69, 61, 50, 255);
            var visibleFloor = new Color32(135, 113, 81, 255);
            System.Array.Fill(colors,unknown);
            for (var y = 0; y < height; y++)
            for (var x = 0; x < width; x++)
            {
                if (!game.Dungeon.IsFloor(x, y) ||
                    (!game.Dungeon.MapSurveyed && !game.Dungeon.IsExplored(x, y))) continue;
                var tint = game.Dungeon.IsVisible(x, y) ? visibleFloor : exploredFloor;
                if (game.Dungeon.IsHazardCell(x,y) && !game.Dungeon.ChannelsSafe)
                    tint = new Color32(145, 71, 41, 255);
                else if (game.Dungeon.HasSemantic(x,y,DungeonCellSemantic.Stair))
                    tint = new Color32(188, 152, 108, 255);
                SetCell(colors, x, y, tint);
            }
            foreach (var door in DungeonDoor.All)
            {
                if (door == null || !door.isActiveAndEnabled || door.IsOpen || !Known(door.transform.position)) continue;
                var cell = Vector2Int.FloorToInt(door.transform.position);
                var p = ProjectCell(cell.x, cell.y);
                var color = door.Locked ? new Color32(211,149,252,255) : new Color32(173,187,196,255);
                for (int i = -3; i <= 3; i++)
                    Paint(colors, p.x + i, p.y + (door.Vertical ? i : -i), color, 1);
            }
            foreach (var box in TreasureChest.All)
                if (box != null && box.ShowOnMap && Known(box.transform.position))
                    SetMarker(colors, box.transform.position, new Color32(237,204,144,255));
            var key = Pickup.FloorKey;
            if (key != null && key.isActiveAndEnabled && Known(key.transform.position))
                SetMarker(colors, key.transform.position, new Color32(211,149,252,255));
            if (game.Encounter != null && Known(game.Encounter.Anchor) &&
                (!game.Encounter.Resolved || drawn.Site.Chapter == 4))
                SetMarker(colors, game.Encounter.Anchor, new Color32(255,235,202,255));
            if (game.Landmark != null && !game.Landmark.Spent)
            {
                var point = game.Landmark.transform.position;
                if (Known(point))
                    SetMarker(colors, point, new Color32(92, 207, 197, 255));
            }
            foreach (var enemy in EnemyController.Living)
                if (enemy != null && IsVisible(enemy.transform.position))
                {
                    if (enemy.IsBoss) SetMarker(colors, enemy.transform.position, new Color32(252,71,41,255));
                    else Set(colors, enemy.transform.position, new Color32(203,49,34,255));
                }
            var portal = ExitPortal.Active;
            if (portal != null)
            {
                if (portal.IsEmpowered || game.Dungeon.MapSurveyed)
                    SetMarker(colors, portal.transform.position, new Color32(245, 126, 35, 255));
            }
            var position = game.Player.transform.position;
            if (pin.HasValue)
            {
                var cell = pin.Value;
                var pixel = ProjectCell(cell.x, cell.y);
                for (int i = -7; i <= 7; i++)
                {
                    int radius = 7 - Mathf.Abs(i);
                    Paint(colors, pixel.x + i, pixel.y + radius, PinColor, 1);
                    Paint(colors, pixel.x + i, pixel.y - radius, PinColor, 1);
                }
                if (atlas.gameObject.activeInHierarchy)
                    guidance.text = $"МЕТКА    ·    {Vector2.Distance(position, drawn.CellCenter(cell)):0.0} кл.    ·    Нажмите на карту, чтобы переместить";
            }
            else guidance.text = "Нажмите на исследованную часть карты, чтобы поставить метку";
            SetMarker(colors, position, new Color32(255, 219, 122, 255));
            var center = ProjectCell(Mathf.FloorToInt(position.x), Mathf.FloorToInt(position.y));
            var heading = IsoWorld.ProjectDirection(game.Player.FacingDirection);
            var offset = new Vector2(heading.x,heading.y * 2f).normalized * (CellScale * 2.4f);
            Paint(colors,center.x + Mathf.RoundToInt(offset.x),center.y + Mathf.RoundToInt(offset.y),
                new Color32(255,241,192,255), 1);
            target.uvRect = Crop(center.x, center.y, 43 * CellScale);
            atlas.uvRect = Crop((left + right) / 2, (top + bottom) / 2,
                Mathf.Max(34 * CellScale, Mathf.Max(right - left, top - bottom) + 10 * CellScale));
            texture.SetPixels32(colors);
            texture.Apply(false);
        }

        private Rect Crop(int x, int y, int size)
        {
            // The unoccupied corners of the isometric texture clamp to the background.
            float scale = 1f / textureSize;
            return new Rect((x - size / 2) * scale, (y - size / 2) * scale, size * scale, size * scale);
        }

        private bool Known(Vector2 position) => drawn.MapSurveyed ||
            drawn.IsExplored(Mathf.FloorToInt(position.x), Mathf.FloorToInt(position.y));

        private bool IsVisible(Vector2 position) =>
            game.Dungeon.IsVisible(Mathf.FloorToInt(position.x), Mathf.FloorToInt(position.y));

        private void Set(Color32[] pixels, Vector2 position, Color32 color)
        {
            var x = Mathf.Clamp(Mathf.FloorToInt(position.x), 0, width - 1);
            var y = Mathf.Clamp(Mathf.FloorToInt(position.y), 0, height - 1);
            var pixel = ProjectCell(x, y);
            Paint(pixels, pixel.x, pixel.y, color, 3);
        }

        private void SetMarker(Color32[] pixels, Vector2 position, Color32 color)
        {
            var x = Mathf.Clamp(Mathf.FloorToInt(position.x), 0, width - 1);
            var y = Mathf.Clamp(Mathf.FloorToInt(position.y), 0, height - 1);
            var pixel = ProjectCell(x, y);
            Paint(pixels, pixel.x, pixel.y, new Color32(30,18,14,255), 6);
            Paint(pixels, pixel.x, pixel.y, color, 4);
            Paint(pixels, pixel.x, pixel.y, new Color32(255,241,208,255), 1);
        }

        private void SetCell(Color32[] pixels, int x, int y, Color32 color)
        {
            var pixel = ProjectCell(x, y);
            Paint(pixels, pixel.x, pixel.y, color, CellScale);
        }

        private Vector2Int ProjectCell(int x, int y) => new Vector2Int(
            (x - y + height) * CellScale,
            (width + height - 1 - x - y) * CellScale);

        private void Paint(Color32[] pixels, int centerX, int centerY, Color32 color, int radius)
        {
            left = Mathf.Min(left,centerX);
            right = Mathf.Max(right,centerX);
            top = Mathf.Max(top,centerY);
            bottom = Mathf.Min(bottom,centerY);
            for (var y = centerY - radius; y <= centerY + radius; y++)
            for (var x = centerX - radius; x <= centerX + radius; x++)
            {
                if (x < 0 || y < 0 || x >= textureSize || y >= textureSize) continue;
                if (radius > 0 && Mathf.Abs(x - centerX) + Mathf.Abs(y - centerY) > radius) continue;
                pixels[y * textureSize + x] = color;
            }
        }

        private void OnDestroy()
        {
            if (texture != null) Destroy(texture);
        }
    }
}
