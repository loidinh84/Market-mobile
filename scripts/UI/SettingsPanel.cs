using System.Collections.Generic;
using System.Threading.Tasks;
using Godot;
using MarketMobile.Core;
using MarketMobile.Utils;

namespace MarketMobile.UI;

/// <summary>
/// Giao diện Túi đồ (tab thứ 5 của LeftSidebar).
/// Hiển thị vật phẩm, đồ tiêu thụ, tài nguyên và túi quà của người chơi.
/// </summary>
public partial class SettingsPanel : Control
{
	public enum BagCategory
	{
		All = 0,
		Recent = 1,
		Items = 2,
		Consumables = 3,
		Resources = 4,
		GiftBags = 5
	}

	private sealed class BagEntry
	{
		public string Id { get; init; }
		public BagCategory Category { get; init; }
		public string Name { get; init; }
		public string Tag { get; init; }
		public string Summary { get; init; }
		public string Description { get; init; }
		public string IconPath { get; init; }
		public Color IconTint { get; init; } = Colors.White;
		public int Quantity { get; init; } = 1;
		public string BadgeText { get; init; }
		public Color AccentColor { get; init; } = new Color(0.95f, 0.78f, 0.28f, 1f);
	}

	[Signal]
	public delegate void GoToShopRequestedEventHandler(int shopTabIndex);

	[Signal]
	public delegate void GoToEventsRequestedEventHandler();

	private static readonly Font OrcishFont = GD.Load<Font>("res://assets/fonts/Nunito-ExtraBold.ttf");

	private static BagCategory _rememberedCategory = BagCategory.All;

	private PlayerDataManager _data;
	private CoinBar _coinBar;
	private CoinBar _rauBar;

	private Button[] _filterButtons;
	private ScrollContainer _itemsScroll;
	private Container _itemsRow;
	private Control _emptyStateBox;
	private Label _emptyLabel;
	private Button _emptyShopBtn;

	// Right inspector showcase
	private Control _showcaseItemWrap;
	private TextureRect _detailIcon;
	private Tween _showcaseFloatTween;

	// Right inspector info & actions
	private Control _detailContent;
	private Control _detailEmptyHint;
	private Label _detailTitle;
	private PanelContainer _tagChip;
	private Label _detailTagLabel;
	private Label _detailQtyLabel;
	private Label _detailSummary;
	private Label _detailDesc;
	private Button _detailActionBtn;
	private Button _openAllBtn;

	// Gift Reward Celebration Modal
	private Control _giftModal;
	private Control _giftBackdrop;
	private Control _chestStage;
	private Control _glowHalo;
	private TextureRect _openingIcon;
	private Label _openingLabel;
	private PanelContainer _rewardDialog;
	private Label _bagSourceLabel;
	private HBoxContainer _rewardsRow;
	private Button _confirmRewardBtn;

	private readonly Dictionary<string, Texture2D> _iconCache = new();
	private readonly List<BagEntry> _visibleEntries = new();
	private BagCategory _currentCategory = BagCategory.All;
	private string _selectedEntryId;
	private BagEntry _selectedEntry;
	private Tween _giftAnimTween;
	private bool _canDismissGiftModal = false;
	private bool _isOpeningGift = false;

	private StyleBox _styleFilterActive;
	private StyleBox _styleFilterInactive;
	private StyleBox _styleFilterHover;
	private StyleBox _styleFilterFocusEmpty;
	private StyleBoxTexture _styleSlotNormal;
	private StyleBoxTexture _styleSlotRare;
	private StyleBoxTexture _styleSlotSelected;

	private static readonly Color ColorTabActiveText = new(1f, 0.99f, 0.94f, 1f);
	private static readonly Color ColorTabActiveOutline = new(0.32f, 0.14f, 0.02f, 0.95f);
	private static readonly Color ColorTabInactiveText = new(0.92f, 0.98f, 0.96f, 0.95f);
	private static readonly Color ColorTabInactiveOutline = new(0.03f, 0.15f, 0.20f, 0.92f);

	public override void _Ready()
	{
		_data = PlayerDataManager.Instance ?? GetNodeOrNull<PlayerDataManager>("/root/PlayerDataManager");

		_coinBar = GetNodeOrNull<CoinBar>("CurrenciesHBox/CoinBar");
		_rauBar = GetNodeOrNull<CoinBar>("CurrenciesHBox/RauBar");

		_filterButtons = new[]
		{
			GetNodeOrNull<Button>("BottomDock/FilterRow/FilterAllBtn"),
			GetNodeOrNull<Button>("BottomDock/FilterRow/FilterRecentBtn"),
			GetNodeOrNull<Button>("BottomDock/FilterRow/FilterItemsBtn"),
			GetNodeOrNull<Button>("BottomDock/FilterRow/FilterConsumablesBtn"),
			GetNodeOrNull<Button>("BottomDock/FilterRow/FilterResourcesBtn"),
			GetNodeOrNull<Button>("BottomDock/FilterRow/FilterGiftBagsBtn")
		};
		_itemsScroll = GetNodeOrNull<ScrollContainer>("BottomDock/TrayPanel/TrayContent/Scroll");
		_itemsRow = GetNodeOrNull<Container>("BottomDock/TrayPanel/TrayContent/Scroll/ScrollMargin/ItemsRow")
			?? GetNodeOrNull<Container>("BottomDock/TrayPanel/TrayContent/Scroll/ItemsRow");
		_emptyStateBox = GetNodeOrNull<Control>("BottomDock/TrayPanel/TrayContent/EmptyStateBox");
		_emptyLabel = GetNodeOrNull<Label>("BottomDock/TrayPanel/TrayContent/EmptyStateBox/EmptyLabel");
		_emptyShopBtn = GetNodeOrNull<Button>("BottomDock/TrayPanel/TrayContent/EmptyStateBox/EmptyShopBtn");

		_showcaseItemWrap = GetNodeOrNull<Control>("UpperStage/InspectorCard/DetailContent/ShowcaseArea/ItemShowcaseWrap");
		_detailIcon = GetNodeOrNull<TextureRect>("UpperStage/InspectorCard/DetailContent/ShowcaseArea/ItemShowcaseWrap/IconRect");

		_detailContent = GetNodeOrNull<Control>("UpperStage/InspectorCard/DetailContent");
		_detailEmptyHint = GetNodeOrNull<Control>("UpperStage/InspectorCard/EmptyHint");
		_detailTitle = GetNodeOrNull<Label>("UpperStage/InspectorCard/DetailContent/TitleBanner/DetailTitle");
		_tagChip = GetNodeOrNull<PanelContainer>("UpperStage/InspectorCard/DetailContent/MetaChipsRow/TagChip");
		_detailTagLabel = GetNodeOrNull<Label>("UpperStage/InspectorCard/DetailContent/MetaChipsRow/TagChip/DetailTag");
		_detailQtyLabel = GetNodeOrNull<Label>("UpperStage/InspectorCard/DetailContent/MetaChipsRow/QtyChip/DetailQty");
		_detailSummary = GetNodeOrNull<Label>("UpperStage/InspectorCard/DetailContent/InfoStack/SummaryCallout/SummaryHBox/DetailSummary")
			?? GetNodeOrNull<Label>("UpperStage/InspectorCard/DetailContent/InfoStack/SummaryCallout/DetailSummary");
		_detailDesc = GetNodeOrNull<Label>("UpperStage/InspectorCard/DetailContent/InfoStack/DetailDesc");
		_detailActionBtn = GetNodeOrNull<Button>("UpperStage/InspectorCard/DetailContent/ActionRow/ActionBtn");
		_openAllBtn = GetNodeOrNull<Button>("UpperStage/InspectorCard/DetailContent/ActionRow/OpenAllBtn");

		_giftModal = GetNodeOrNull<Control>("GiftRewardModal");
		_giftBackdrop = GetNodeOrNull<Control>("GiftRewardModal/Backdrop");
		_chestStage = GetNodeOrNull<Control>("GiftRewardModal/Center/ChestStage");
		_glowHalo = GetNodeOrNull<Control>("GiftRewardModal/Center/ChestStage/GlowHalo");
		_openingIcon = GetNodeOrNull<TextureRect>("GiftRewardModal/Center/ChestStage/OpeningIcon");
		_openingLabel = GetNodeOrNull<Label>("GiftRewardModal/Center/ChestStage/OpeningLabel");
		_rewardDialog = GetNodeOrNull<PanelContainer>("GiftRewardModal/Center/RewardDialog");
		_bagSourceLabel = GetNodeOrNull<Label>("GiftRewardModal/Center/RewardDialog/VBox/BagSourceLabel");
		_rewardsRow = GetNodeOrNull<HBoxContainer>("GiftRewardModal/Center/RewardDialog/VBox/RewardsRow");
		_confirmRewardBtn = GetNodeOrNull<Button>("GiftRewardModal/Center/RewardDialog/VBox/ConfirmBtn");

		if (_giftModal != null) _giftModal.Visible = false;
		if (_giftBackdrop != null) _giftBackdrop.GuiInput += OnGiftBackdropInput;
		if (_confirmRewardBtn != null) _confirmRewardBtn.Pressed += CloseGiftRewardModal;

		InitStyles();

		for (int i = 0; i < _filterButtons.Length; i++)
		{
			int catIndex = i;
			if (_filterButtons[i] != null)
			{
				AudioManager.SuppressAutoClick(_filterButtons[i]);
				_filterButtons[i].Pressed += () => SwitchCategory((BagCategory)catIndex, playSfx: true);
			}
		}

		if (_emptyShopBtn != null) _emptyShopBtn.Pressed += OnEmptyActionPressed;
		if (_detailActionBtn != null) _detailActionBtn.Pressed += OnDetailActionPressed;
		if (_openAllBtn != null) _openAllBtn.Pressed += OnOpenAllGiftPressed;

		if (_data != null)
		{
			_coinBar?.SetCoins(_data.Coins, animate: false);
			_rauBar?.SetCoins(_data.Rau, animate: false);
			_data.InventoryChanged += OnInventoryDataChanged;
			_data.CurrenciesChanged += OnCurrenciesDataChanged;
			_data.GachaStateChanged += OnGachaStateChanged;
			_data.RedDotSettingChanged += OnRedDotSettingChanged;
		}

		UIButtonHelper.AttachToAllButtons(this);
		MobileUiHelper.AttachElasticOverscroll(_itemsScroll);
		StartShowcaseFloatAnimation();
		SwitchCategory(_rememberedCategory);
	}

	public override void _ExitTree()
	{
		_giftAnimTween?.Kill();
		_showcaseFloatTween?.Kill();
		if (_data != null)
		{
			_data.InventoryChanged -= OnInventoryDataChanged;
			_data.CurrenciesChanged -= OnCurrenciesDataChanged;
			_data.GachaStateChanged -= OnGachaStateChanged;
			_data.RedDotSettingChanged -= OnRedDotSettingChanged;
		}
	}

	/// <summary>
	/// Đưa popup mở quà lên overlay host dùng chung của LobbyScreen để phủ trên LeftSidebar.
	/// </summary>
	public void ConfigureModalHost(Control modalHost)
	{
		if (modalHost != null && _giftModal != null && _giftModal.GetParent() != modalHost)
		{
			_giftModal.Reparent(modalHost, keepGlobalTransform: false);
		}
	}

	/// <summary>
	/// Áp dụng lề vùng an toàn (camera đục lỗ / tai thỏ) riêng cho khối Túi đồ và thanh tiền tệ,
	/// giữ gốc SettingsPanel phủ kín toàn màn hình.
	/// </summary>
	public void ApplyShellSafeArea(float leftInset, float rightInset)
	{
		var currencies = GetNodeOrNull<Control>("CurrenciesHBox");
		if (currencies != null)
		{
			currencies.OffsetLeft = -846f - rightInset;
			currencies.OffsetRight = -44f - rightInset;
		}
		var upperStage = GetNodeOrNull<Control>("UpperStage");
		if (upperStage != null)
		{
			upperStage.OffsetLeft = -542f - rightInset;
			upperStage.OffsetRight = -30f - rightInset;
		}
		var bottomDock = GetNodeOrNull<Control>("BottomDock");
		if (bottomDock != null)
		{
			bottomDock.OffsetLeft = 374f + leftInset;
			bottomDock.OffsetRight = -566f - rightInset;
		}
	}

	public void RefreshInventory()
	{
		if (_data != null)
		{
			_coinBar?.SetCoins(_data.Coins, animate: false);
			_rauBar?.SetCoins(_data.Rau, animate: false);
		}
		RebuildGrid();
	}

	private void OnInventoryDataChanged()
	{
		if (IsVisibleInTree())
		{
			RebuildGrid();
		}
	}

	private void OnCurrenciesDataChanged(int coins, int rau)
	{
		bool visible = IsVisibleInTree();
		_coinBar?.SetCoins(coins, animate: visible);
		_rauBar?.SetCoins(rau, animate: visible);
		if (visible)
		{
			RebuildGrid();
		}
	}

	private void OnGachaStateChanged(int tickets, int pityCount)
	{
		if (IsVisibleInTree())
		{
			RebuildGrid();
		}
	}

	private void InitStyles()
	{
		if (_filterButtons[0] != null) _styleFilterActive = _filterButtons[0].GetThemeStylebox("normal");
		if (_filterButtons[1] != null)
		{
			_styleFilterInactive = _filterButtons[1].GetThemeStylebox("normal");
			_styleFilterHover = _filterButtons[1].GetThemeStylebox("hover");
		}
		_styleFilterHover ??= _styleFilterInactive;
		_styleFilterFocusEmpty = new StyleBoxEmpty();

		_styleSlotNormal = CreateSlotStyle("res://assets/sprites/ui/inventory_ui/slots/slot_inv_normal.png");
		_styleSlotRare = CreateSlotStyle("res://assets/sprites/ui/inventory_ui/slots/slot_inv_rare_purple.png");
		_styleSlotSelected = CreateSlotStyle("res://assets/sprites/ui/inventory_ui/slots/slot_inv_selected.png");
	}

	private static StyleBoxTexture CreateSlotStyle(string texturePath) => new()
	{
		Texture = GD.Load<Texture2D>(texturePath),
		TextureMarginLeft = 20,
		TextureMarginTop = 20,
		TextureMarginRight = 20,
		TextureMarginBottom = 20
	};

	private static StyleBoxFlat MakeRoundedStyle(Color bg, Color border, int borderWidth, int radius, int padX = 14, int padY = 8) => new()
	{
		BgColor = bg,
		BorderWidthLeft = borderWidth,
		BorderWidthTop = borderWidth,
		BorderWidthRight = borderWidth,
		BorderWidthBottom = borderWidth,
		BorderColor = border,
		CornerRadiusTopLeft = radius,
		CornerRadiusTopRight = radius,
		CornerRadiusBottomRight = radius,
		CornerRadiusBottomLeft = radius,
		ContentMarginLeft = padX,
		ContentMarginTop = padY,
		ContentMarginRight = padX,
		ContentMarginBottom = padY
	};

	private void SwitchCategory(BagCategory category, bool playSfx = false)
	{
		if (playSfx && category != _currentCategory)
		{
			AudioManager.Instance?.PlayTabSwitchSfx();
		}
		_currentCategory = category;
		_rememberedCategory = category;
		for (int i = 0; i < _filterButtons.Length; i++)
		{
			var btn = _filterButtons[i];
			if (btn == null) continue;
			bool active = i == (int)category;
			var textColor = active ? ColorTabActiveText : ColorTabInactiveText;
			var outlineColor = active ? ColorTabActiveOutline : ColorTabInactiveOutline;

			if (active && _styleFilterActive != null)
			{
				btn.AddThemeStyleboxOverride("normal", _styleFilterActive);
				btn.AddThemeStyleboxOverride("hover", _styleFilterActive);
				btn.AddThemeStyleboxOverride("pressed", _styleFilterActive);
				btn.AddThemeStyleboxOverride("hover_pressed", _styleFilterActive);
			}
			else if (_styleFilterInactive != null)
			{
				btn.AddThemeStyleboxOverride("normal", _styleFilterInactive);
				btn.AddThemeStyleboxOverride("hover", _styleFilterHover ?? _styleFilterInactive);
				btn.AddThemeStyleboxOverride("pressed", _styleFilterActive ?? _styleFilterInactive);
				btn.AddThemeStyleboxOverride("hover_pressed", _styleFilterActive ?? _styleFilterInactive);
			}

			if (_styleFilterFocusEmpty != null)
			{
				btn.AddThemeStyleboxOverride("focus", _styleFilterFocusEmpty);
			}

			btn.CustomMinimumSize = new Vector2(btn.CustomMinimumSize.X, active ? 74f : 68f);
			btn.AddThemeColorOverride("font_color", textColor);
			btn.AddThemeColorOverride("font_hover_color", ColorTabActiveText);
			btn.AddThemeColorOverride("font_pressed_color", ColorTabActiveText);
			btn.AddThemeColorOverride("font_focus_color", textColor);
			btn.AddThemeColorOverride("font_outline_color", outlineColor);
			btn.AddThemeConstantOverride("outline_size", active ? 4 : 3);
			btn.AddThemeFontSizeOverride("font_size", active ? 30 : 28);
		}

		if (_itemsScroll != null)
		{
			_itemsScroll.ScrollHorizontal = 0;
			_itemsScroll.ScrollVertical = 0;
		}

		RebuildGrid();
	}

	private List<BagEntry> CollectEntries()
	{
		var all = new List<BagEntry>();

		// 1. Túi quà đang có
		foreach (var bag in GameCatalog.GiftBags)
		{
			int qty = _data?.GetItemQuantity(bag.Id) ?? 0;
			if (qty <= 0) continue;

			all.Add(new BagEntry
			{
				Id = bag.Id,
				Category = BagCategory.GiftBags,
				Name = bag.Name,
				Tag = bag.Tag,
				Summary = bag.Summary,
				Description = bag.Description,
				IconPath = bag.IconPath,
				IconTint = bag.IconTint,
				Quantity = qty,
				BadgeText = $"x{qty}",
				AccentColor = new Color(1.0f, 0.56f, 0.78f, 1f)
			});
		}

		// 2. Tài nguyên (Vé Rương, Vàng, Rau Sạch)
		int tickets = _data?.GachaTickets ?? 0;
		all.Add(new BagEntry
		{
			Id = "res_gacha_ticket",
			Category = BagCategory.Resources,
			Name = "Vé Rương May Mắn",
			Tag = "Tài nguyên",
			Summary = "Dùng mở Rương May Mắn",
			Description = "Sử dụng tại mục Sự kiện -> Rương May Mắn để rút thưởng Vàng, Rau và vật phẩm hiếm.",
			IconPath = "res://assets/sprites/icons/ticket.png",
			IconTint = Colors.White,
			Quantity = tickets,
			BadgeText = $"x{tickets}",
			AccentColor = new Color(1.0f, 0.78f, 0.25f, 1f)
		});

		int coins = _data?.Coins ?? 0;
		all.Add(new BagEntry
		{
			Id = "res_coins",
			Category = BagCategory.Resources,
			Name = "Vàng Chợ",
			Tag = "Tài nguyên",
			Summary = "Tiền tệ chính mua sắm & nâng cấp",
			Description = "Dùng để mua vật phẩm ở Cửa hàng, mở khóa và nâng cấp chỉ số nhân vật.",
			IconPath = "res://assets/sprites/icons/coin.png",
			IconTint = Colors.White,
			Quantity = coins,
			BadgeText = $"{coins:N0}",
			AccentColor = new Color(1.0f, 0.84f, 0.22f, 1f)
		});

		int rau = _data?.Rau ?? 0;
		all.Add(new BagEntry
		{
			Id = "res_rau",
			Category = BagCategory.Resources,
			Name = "Rau Sạch",
			Tag = "Tài nguyên",
			Summary = "Tài nguyên quý hiếm",
			Description = "Dùng để đổi vật phẩm đặc biệt, mở khóa nhân vật/trang phục và giao dịch Chợ phiên.",
			IconPath = "res://assets/sprites/icons/rau.png",
			IconTint = Colors.White,
			Quantity = rau,
			BadgeText = $"{rau:N0}",
			AccentColor = new Color(0.45f, 0.94f, 0.45f, 1f)
		});

		// 3. Vật phẩm & Đồ tiêu thụ đã sở hữu (Trang phục không nằm trong Túi đồ)
		foreach (var item in GameCatalog.Consumables)
		{
			int qty = _data?.GetItemQuantity(item.Id) ?? 0;
			if (qty <= 0) continue;

			all.Add(new BagEntry
			{
				Id = item.Id,
				Category = item.IsConsumable ? BagCategory.Consumables : BagCategory.Items,
				Name = item.Name,
				Tag = item.IsConsumable ? "Tiêu thụ" : item.Tag,
				Summary = item.Summary,
				Description = item.Description,
				IconPath = item.IconPath,
				IconTint = item.IconTint,
				Quantity = qty,
				BadgeText = $"x{qty}",
				AccentColor = item.IsConsumable
					? new Color(0.45f, 0.95f, 0.65f, 1f)
					: new Color(0.35f, 0.85f, 0.98f, 1f)
			});
		}

		if (_currentCategory == BagCategory.All)
		{
			return all;
		}

		if (_currentCategory == BagCategory.Recent)
		{
			var byId = new Dictionary<string, BagEntry>();
			foreach (var entry in all)
			{
				byId[entry.Id] = entry;
			}

			var recentList = new List<BagEntry>();
			var added = new HashSet<string>();
			if (_data?.RecentItemIds != null)
			{
				foreach (var recentId in _data.RecentItemIds)
				{
					if (byId.TryGetValue(recentId, out var entry) && added.Add(recentId))
					{
						recentList.Add(entry);
					}
				}
			}

			foreach (var entry in all)
			{
				if (entry.Id != "res_coins" && entry.Id != "res_rau" && added.Add(entry.Id))
				{
					recentList.Add(entry);
				}
			}
			return recentList;
		}

		var filtered = new List<BagEntry>();
		foreach (var entry in all)
		{
			if (entry.Category == _currentCategory)
			{
				filtered.Add(entry);
			}
		}
		return filtered;
	}

	private void RebuildGrid()
	{
		if (_itemsRow == null) return;

		for (int i = _itemsRow.GetChildCount() - 1; i >= 0; i--)
		{
			var child = _itemsRow.GetChild(i);
			_itemsRow.RemoveChild(child);
			child.QueueFree();
		}

		_visibleEntries.Clear();
		_visibleEntries.AddRange(CollectEntries());
		UpdateGiftBagTabBreadcrumb();

		bool hasItems = _visibleEntries.Count > 0;
		if (_itemsScroll != null) _itemsScroll.Visible = hasItems;
		if (_emptyStateBox != null) _emptyStateBox.Visible = !hasItems;

		if (!hasItems)
		{
			if (_emptyLabel != null)
			{
				_emptyLabel.Text = _currentCategory switch
				{
					BagCategory.Consumables => "Bạn chưa có vật phẩm tiêu thụ nào.\nHãy ghé Cửa hàng để mua Bình Trà Thảo Mộc, Ớt Hiểm hoặc Lộc Vàng!",
					BagCategory.Items => "Bạn chưa có vật phẩm bổ trợ nào.\nHãy ghé Cửa hàng để trang bị thêm!",
					BagCategory.GiftBags => "Bạn chưa có túi quà nào.\nHãy mở Rương May Mắn ở mục Sự kiện để săn Túi Lộc!",
					BagCategory.Recent => "Chưa có vật phẩm nào mới nhận gần đây.",
					_ => "Túi đồ hiện đang trống."
				};
			}
			if (_emptyShopBtn != null)
			{
				_emptyShopBtn.Text = _currentCategory == BagCategory.GiftBags ? "Đi tới Sự kiện" : "Ghé Cửa hàng";
			}
			_selectedEntry = null;
			_selectedEntryId = null;
			UpdateInspector();
			return;
		}

		BagEntry nextSelected = null;
		foreach (var entry in _visibleEntries)
		{
			if (entry.Id == _selectedEntryId)
			{
				nextSelected = entry;
				break;
			}
		}
		nextSelected ??= _visibleEntries[0];
		_selectedEntry = nextSelected;
		_selectedEntryId = nextSelected.Id;

		foreach (var entry in _visibleEntries)
		{
			bool isSelected = entry.Id == _selectedEntryId;
			_itemsRow.AddChild(BuildSlotCard(entry, isSelected));
		}

		UpdateInspector();
	}

	private static bool IsRareEntry(BagEntry entry) =>
		entry != null && (entry.Id == "res_gacha_ticket" || entry.Category == BagCategory.GiftBags);

	private Control BuildSlotCard(BagEntry entry, bool isSelected)
	{
		var btn = new Button
		{
			CustomMinimumSize = new Vector2(172, 206),
			SizeFlagsHorizontal = SizeFlags.ShrinkCenter,
			SizeFlagsVertical = SizeFlags.ShrinkCenter,
			FocusMode = FocusModeEnum.None,
			Flat = true,
			MouseFilter = MouseFilterEnum.Pass,
			MouseDefaultCursorShape = CursorShape.PointingHand
		};
		btn.AddThemeStyleboxOverride("normal", _styleFilterFocusEmpty);
		btn.AddThemeStyleboxOverride("hover", _styleFilterFocusEmpty);
		btn.AddThemeStyleboxOverride("pressed", _styleFilterFocusEmpty);
		btn.AddThemeStyleboxOverride("focus", _styleFilterFocusEmpty);
		btn.Pressed += () =>
		{
			if (MobileUiHelper.WasScrollDraggedRecently) return;
			SelectEntry(entry.Id);
		};

		var vbox = new VBoxContainer
		{
			MouseFilter = MouseFilterEnum.Ignore,
			Alignment = BoxContainer.AlignmentMode.Begin
		};
		vbox.SetAnchorsPreset(LayoutPreset.FullRect);
		vbox.AddThemeConstantOverride("separation", 6);
		btn.AddChild(vbox);

		var slotFrame = new PanelContainer
		{
			CustomMinimumSize = new Vector2(142, 142),
			SizeFlagsHorizontal = SizeFlags.ShrinkCenter,
			MouseFilter = MouseFilterEnum.Ignore
		};
		var frameStyle = isSelected
			? _styleSlotSelected
			: (IsRareEntry(entry) ? _styleSlotRare : _styleSlotNormal);
		if (frameStyle != null)
		{
			slotFrame.AddThemeStyleboxOverride("panel", frameStyle);
		}
		vbox.AddChild(slotFrame);

		var slotInner = new Control { MouseFilter = MouseFilterEnum.Ignore };
		slotFrame.AddChild(slotInner);

		var iconTex = new TextureRect
		{
			Texture = LoadIcon(entry.IconPath),
			Modulate = entry.IconTint,
			ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
			StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
			MouseFilter = MouseFilterEnum.Ignore
		};
		iconTex.SetAnchorsPreset(LayoutPreset.FullRect);
		iconTex.OffsetLeft = 18;
		iconTex.OffsetTop = 14;
		iconTex.OffsetRight = -18;
		iconTex.OffsetBottom = -26;
		slotInner.AddChild(iconTex);

		var qtyLabel = new Label
		{
			Text = entry.BadgeText ?? $"x{entry.Quantity}",
			HorizontalAlignment = HorizontalAlignment.Right,
			VerticalAlignment = VerticalAlignment.Bottom,
			MouseFilter = MouseFilterEnum.Ignore
		};
		qtyLabel.SetAnchorsPreset(LayoutPreset.BottomWide);
		qtyLabel.OffsetLeft = 10;
		qtyLabel.OffsetRight = -12;
		qtyLabel.OffsetTop = -34;
		qtyLabel.OffsetBottom = -8;
		qtyLabel.AddThemeFontOverride("font", OrcishFont);
		qtyLabel.AddThemeFontSizeOverride("font_size", 24);
		qtyLabel.AddThemeColorOverride("font_color", new Color(1f, 0.99f, 0.95f, 1f));
		qtyLabel.AddThemeColorOverride("font_outline_color", new Color(0.03f, 0.12f, 0.16f, 0.96f));
		qtyLabel.AddThemeConstantOverride("outline_size", 4);
		slotInner.AddChild(qtyLabel);

		var nameLabel = new Label
		{
			Text = entry.Name,
			CustomMinimumSize = new Vector2(168, 56),
			HorizontalAlignment = HorizontalAlignment.Center,
			VerticalAlignment = VerticalAlignment.Top,
			AutowrapMode = TextServer.AutowrapMode.WordSmart,
			ClipText = true,
			MouseFilter = MouseFilterEnum.Ignore
		};
		nameLabel.AddThemeFontOverride("font", OrcishFont);
		nameLabel.AddThemeFontSizeOverride("font_size", 20);
		nameLabel.AddThemeConstantOverride("line_spacing", -2);
		nameLabel.AddThemeColorOverride("font_color", isSelected ? new Color(1f, 0.96f, 0.78f, 1f) : new Color(0.92f, 0.98f, 0.96f, 0.95f));
		nameLabel.AddThemeColorOverride("font_outline_color", new Color(0.02f, 0.12f, 0.16f, 0.92f));
		nameLabel.AddThemeConstantOverride("outline_size", 3);
		vbox.AddChild(nameLabel);

		UIButtonHelper.AttachBounceEffect(btn, targetControl: slotFrame);
		return btn;
	}

	private void SelectEntry(string entryId)
	{
		_selectedEntryId = entryId;
		RebuildGrid();
	}

	private void OnRedDotSettingChanged(bool enabled)
	{
		UpdateGiftBagTabBreadcrumb();
	}

	private void UpdateGiftBagTabBreadcrumb()
	{
		if (_filterButtons == null || _filterButtons.Length <= (int)BagCategory.GiftBags || _data == null) return;
		var giftTabBtn = _filterButtons[(int)BagCategory.GiftBags];
		if (giftTabBtn == null) return;
		int totalBags = 0;
		foreach (var bag in GameCatalog.GiftBags)
		{
			totalBags += Mathf.Max(0, _data.GetItemQuantity(bag.Id));
		}
		MobileUiHelper.SetControlRedDot(giftTabBtn, totalBags > 0, totalBags, null, new Vector2(4f, -4f));
	}

	private void StartShowcaseFloatAnimation()
	{
		if (_detailIcon == null) return;
		_showcaseFloatTween?.Kill();
		_detailIcon.Position = Vector2.Zero;
		_showcaseFloatTween = CreateTween().SetLoops();
		_showcaseFloatTween.SetTrans(Tween.TransitionType.Sine).SetEase(Tween.EaseType.InOut);
		_showcaseFloatTween.TweenProperty(_detailIcon, "position:y", -7f, 1.45f);
		_showcaseFloatTween.TweenProperty(_detailIcon, "position:y", 4f, 1.45f);
	}

	private void UpdateInspector()
	{
		bool hasSelection = _selectedEntry != null;
		if (_detailContent != null) _detailContent.Visible = hasSelection;
		if (_detailEmptyHint != null) _detailEmptyHint.Visible = !hasSelection;
		if (_showcaseItemWrap != null) _showcaseItemWrap.Visible = hasSelection;
		if (!hasSelection) return;

		if (_detailIcon != null)
		{
			_detailIcon.Texture = LoadIcon(_selectedEntry.IconPath);
			_detailIcon.Modulate = _selectedEntry.IconTint;
		}
		if (_detailTitle != null)
		{
			string titleText = _selectedEntry.Name ?? string.Empty;
			_detailTitle.Text = titleText;
			int titleSize = titleText.Length >= 20 ? 24 : (titleText.Length >= 15 ? 27 : 30);
			_detailTitle.AddThemeFontSizeOverride("font_size", titleSize);
		}
		if (_detailTagLabel != null)
		{
			_detailTagLabel.Text = string.IsNullOrWhiteSpace(_selectedEntry.Tag) ? "Vật phẩm" : _selectedEntry.Tag;
			_detailTagLabel.AddThemeColorOverride("font_color", _selectedEntry.AccentColor.Lerp(Colors.White, 0.25f));
		}
		if (_detailQtyLabel != null)
		{
			_detailQtyLabel.Text = (_selectedEntry.Id == "res_coins" || _selectedEntry.Id == "res_rau")
				? $"Đang có: {_selectedEntry.Quantity:N0}"
				: $"Sở hữu: x{_selectedEntry.Quantity}";
			_detailQtyLabel.AddThemeColorOverride("font_color", new Color(1f, 0.93f, 0.64f, 1f));
		}
		if (_detailSummary != null)
		{
			_detailSummary.Text = _selectedEntry.Summary;
		}
		if (_detailDesc != null)
		{
			_detailDesc.Text = _selectedEntry.Description;
		}

		bool isGiftBag = _selectedEntry.Category == BagCategory.GiftBags;
		if (_detailActionBtn != null)
		{
			_detailActionBtn.Visible = true;
			_detailActionBtn.Disabled = _isOpeningGift;
			if (isGiftBag)
			{
				_detailActionBtn.Text = _selectedEntry.Quantity >= 2 ? "Mở 1 túi" : "Mở Túi Quà";
			}
			else if (_selectedEntry.Id == "res_gacha_ticket")
			{
				_detailActionBtn.Text = "Mở Rương May Mắn";
			}
			else if (_selectedEntry.Category == BagCategory.Resources)
			{
				_detailActionBtn.Visible = false;
			}
			else
			{
				_detailActionBtn.Text = "Mua thêm ở Cửa hàng";
			}
		}

		if (_openAllBtn != null)
		{
			bool showBatch = isGiftBag && _selectedEntry.Quantity >= 2;
			_openAllBtn.Visible = showBatch;
			_openAllBtn.Disabled = _isOpeningGift;
			if (showBatch)
			{
				int batchCount = Mathf.Min(_selectedEntry.Quantity, 10);
				_openAllBtn.Text = batchCount == _selectedEntry.Quantity
					? $"Mở tất cả (x{batchCount})"
					: $"Mở nhanh x{batchCount}";
			}
		}
	}

	private void OnOpenAllGiftPressed()
	{
		if (_selectedEntry == null || _selectedEntry.Category != BagCategory.GiftBags || _isOpeningGift || _data == null) return;
		int count = Mathf.Clamp(_selectedEntry.Quantity, 1, 10);
		if (count <= 1)
		{
			OnDetailActionPressed();
			return;
		}

		string giftId = _selectedEntry.Id;
		string bagName = _selectedEntry.Name;
		string iconPath = _selectedEntry.IconPath;
		Color iconTint = _selectedEntry.IconTint;

		if (_data.IsOnlineSession && ApiClient.Instance != null)
		{
			_ = OpenGiftBatchOnlineAsync(giftId, bagName, iconPath, iconTint, count);
			return;
		}

		var combined = new List<PlayerDataManager.GiftRewardEntry>();
		int opened = 0;
		for (int i = 0; i < count; i++)
		{
			if (!_data.TryOpenGiftBag(giftId, out var batchRewards, out _)) break;
			opened++;
			MergeGiftRewards(combined, batchRewards);
		}
		if (opened > 0)
		{
			MobileUiHelper.HapticMedium();
			RebuildGrid();
			PlayGiftRewardAnimation($"{bagName} (x{opened})", iconPath, iconTint, combined);
			TriggerCurrencyFlyForRewards(combined);
		}
	}

	private async Task OpenGiftBatchOnlineAsync(string giftId, string bagName, string iconPath, Color iconTint, int count)
	{
		var api = ApiClient.Instance;
		if (api == null || _data == null) return;

		_isOpeningGift = true;
		if (_detailActionBtn != null) _detailActionBtn.Disabled = true;
		if (_openAllBtn != null)
		{
			_openAllBtn.Disabled = true;
			_openAllBtn.Text = $"Đang mở 0/{count}...";
		}

		var combined = new List<PlayerDataManager.GiftRewardEntry>();
		int opened = 0;
		string lastError = string.Empty;
		try
		{
			for (int i = 0; i < count; i++)
			{
				var res = await api.OpenGiftAsync(giftId);
				if (!IsInstanceValid(this) || !IsInsideTree()) return;
				if (!res.Success || res.Data == null)
				{
					lastError = string.IsNullOrWhiteSpace(res.Message) ? "Không thể mở túi quà lúc này!" : res.Message;
					break;
				}

				_data.ApplyServerOpenGift(res.Data, out var stepRewards, out _);
				MergeGiftRewards(combined, stepRewards);
				opened++;
				if (IsInstanceValid(_openAllBtn)) _openAllBtn.Text = $"Đang mở {opened}/{count}...";
			}

			if (opened > 0)
			{
				MobileUiHelper.HapticMedium();
				RebuildGrid();
				PlayGiftRewardAnimation($"{bagName} (x{opened})", iconPath, iconTint, combined);
				TriggerCurrencyFlyForRewards(combined);
			}
			else if (!string.IsNullOrEmpty(lastError))
			{
				MobileUiHelper.ShowCenterToast(this, lastError, 2.4f);
			}
		}
		finally
		{
			_isOpeningGift = false;
			if (IsInstanceValid(this) && IsInsideTree())
			{
				UpdateInspector();
			}
		}
	}

	private static void MergeGiftRewards(List<PlayerDataManager.GiftRewardEntry> target, List<PlayerDataManager.GiftRewardEntry> incoming)
	{
		if (incoming == null) return;
		foreach (var item in incoming)
		{
			if (item == null) continue;
			int existingIdx = target.FindIndex(x => x.Name == item.Name && x.IconPath == item.IconPath);
			if (existingIdx >= 0)
			{
				var existing = target[existingIdx];
				int curVal = ParseLeadingInt(existing.AmountText);
				int addVal = ParseLeadingInt(item.AmountText);
				if (curVal > 0 && addVal > 0)
				{
					string prefix = existing.AmountText.StartsWith("x") ? "x" : "+";
					string suffix = existing.AmountText.Contains("Vàng") ? " Vàng"
						: (existing.AmountText.Contains("Rau") ? " Rau"
						: (existing.AmountText.Contains("Vé") ? " Vé" : ""));
					target[existingIdx] = new PlayerDataManager.GiftRewardEntry
					{
						Name = existing.Name,
						AmountText = $"{prefix}{(curVal + addVal):N0}{suffix}",
						IconPath = existing.IconPath,
						IconTint = existing.IconTint,
						AccentColor = existing.AccentColor
					};
					continue;
				}
			}
			target.Add(new PlayerDataManager.GiftRewardEntry
			{
				Name = item.Name,
				AmountText = item.AmountText,
				IconPath = item.IconPath,
				IconTint = item.IconTint,
				AccentColor = item.AccentColor
			});
		}
	}

	private static int ParseLeadingInt(string text)
	{
		if (string.IsNullOrWhiteSpace(text)) return 0;
		var sb = new System.Text.StringBuilder();
		foreach (char ch in text)
		{
			if (char.IsDigit(ch)) sb.Append(ch);
			else if (sb.Length > 0 && ch != ',' && ch != '.') break;
		}
		return int.TryParse(sb.ToString(), out int val) ? val : 0;
	}

	private void TriggerCurrencyFlyForRewards(List<PlayerDataManager.GiftRewardEntry> rewards)
	{
		if (rewards == null || !IsInsideTree()) return;
		Vector2 origin = GetViewportRect().Size * 0.5f;
		bool flewGold = false;
		bool flewRau = false;
		foreach (var r in rewards)
		{
			if (r == null) continue;
			if (!flewGold && _coinBar != null && ((r.IconPath?.Contains("coin") ?? false) || (r.Name?.Contains("Vàng") ?? false)))
			{
				flewGold = true;
				MobileUiHelper.PlayCurrencyFlyEffect(this, "res://assets/sprites/icons/coin.png", origin, _coinBar.GetIconGlobalCenter(), 7, () => _coinBar?.PlayReceivePulse());
			}
			if (!flewRau && _rauBar != null && ((r.IconPath?.Contains("rau") ?? false) || (r.Name?.Contains("Rau") ?? false)))
			{
				flewRau = true;
				MobileUiHelper.PlayCurrencyFlyEffect(this, "res://assets/sprites/icons/rau.png", origin, _rauBar.GetIconGlobalCenter(), 6, () => _rauBar?.PlayReceivePulse());
			}
		}
	}

	private void OnDetailActionPressed()
	{
		if (_selectedEntry == null) return;

		if (_selectedEntry.Category == BagCategory.GiftBags)
		{
			if (_isOpeningGift) return;
			var openedGiftId = _selectedEntry.Id;
			var openedBagName = _selectedEntry.Name;
			var openedIconPath = _selectedEntry.IconPath;
			var openedIconTint = _selectedEntry.IconTint;

			if (_data != null && _data.IsOnlineSession && ApiClient.Instance != null)
			{
				_ = OpenGiftOnlineAsync(openedGiftId, openedBagName, openedIconPath, openedIconTint);
				return;
			}

			if (_data != null && _data.TryOpenGiftBag(openedGiftId, out var rewards, out _))
			{
				MobileUiHelper.HapticMedium();
				RebuildGrid();
				PlayGiftRewardAnimation(openedBagName, openedIconPath, openedIconTint, rewards);
				TriggerCurrencyFlyForRewards(rewards);
			}
		}
		else if (_selectedEntry.Id == "res_gacha_ticket")
		{
			EmitSignal(SignalName.GoToEventsRequested);
		}
		else if (_selectedEntry.Category != BagCategory.Resources)
		{
			EmitSignal(SignalName.GoToShopRequested, 1);
		}
	}

	private async Task OpenGiftOnlineAsync(string giftId, string bagName, string iconPath, Color iconTint)
	{
		var api = ApiClient.Instance;
		if (api == null || _data == null) return;

		_isOpeningGift = true;
		if (_detailActionBtn != null)
		{
			_detailActionBtn.Disabled = true;
			_detailActionBtn.Text = "Đang mở túi quà...";
		}

		try
		{
			var res = await api.OpenGiftAsync(giftId);
			if (!IsInstanceValid(this) || !IsInsideTree()) return;

			if (res.Success && res.Data != null)
			{
				MobileUiHelper.HapticMedium();
				_data.ApplyServerOpenGift(res.Data, out var rewards, out _);
				RebuildGrid();
				PlayGiftRewardAnimation(bagName, iconPath, iconTint, rewards);
				TriggerCurrencyFlyForRewards(rewards);
			}
			else
			{
				string errMsg = string.IsNullOrWhiteSpace(res.Message)
					? "Không thể mở túi quà lúc này!"
					: res.Message;
				MobileUiHelper.ShowCenterToast(this, errMsg, 2.4f);
			}
		}
		finally
		{
			_isOpeningGift = false;
			if (IsInstanceValid(this) && IsInsideTree())
			{
				UpdateInspector();
			}
		}
	}

	private void PlayGiftRewardAnimation(string bagName, string iconPath, Color iconTint, List<PlayerDataManager.GiftRewardEntry> rewards)
	{
		if (_giftModal == null) return;

		_giftAnimTween?.Kill();
		_canDismissGiftModal = false;
		_giftModal.Visible = true;
		_giftModal.MoveToFront();

		if (_giftBackdrop != null) _giftBackdrop.Modulate = new Color(1, 1, 1, 0);
		if (_chestStage != null) _chestStage.Visible = true;
		if (_rewardDialog != null) _rewardDialog.Visible = false;

		if (_openingIcon != null)
		{
			_openingIcon.Texture = LoadIcon(iconPath);
			_openingIcon.Modulate = iconTint;
			_openingIcon.PivotOffset = _openingIcon.CustomMinimumSize / 2f;
			_openingIcon.Scale = new Vector2(0.45f, 0.45f);
			_openingIcon.RotationDegrees = 0f;
		}
		if (_glowHalo != null)
		{
			_glowHalo.PivotOffset = _glowHalo.CustomMinimumSize / 2f;
			_glowHalo.Scale = new Vector2(0.55f, 0.55f);
			_glowHalo.Modulate = new Color(1, 1, 1, 0.4f);
		}
		if (_openingLabel != null)
		{
			_openingLabel.Text = $"Đang mở {bagName}...";
			_openingLabel.Modulate = Colors.White;
		}

		if (_bagSourceLabel != null) _bagSourceLabel.Text = $"Phần thưởng từ {bagName}";

		var cardList = new List<Control>();
		if (_rewardsRow != null)
		{
			foreach (Node child in _rewardsRow.GetChildren())
			{
				child.QueueFree();
			}

			foreach (var r in rewards)
			{
				var card = BuildGiftRewardCard(r);
				card.Modulate = new Color(1, 1, 1, 0);
				card.Scale = new Vector2(0.4f, 0.4f);
				_rewardsRow.AddChild(card);
				cardList.Add(card);
			}
		}

		// Bước 1: Fade nền + rung lắc túi quà như rương kho báu
		AudioManager.Instance?.PlaySfx("chest", -10f, 0f);
		_giftAnimTween = CreateTween();
		if (_giftBackdrop != null)
		{
			_giftAnimTween.TweenProperty(_giftBackdrop, "modulate:a", 1f, 0.16f);
		}

		if (_openingIcon != null)
		{
			_giftAnimTween.Parallel().TweenProperty(_openingIcon, "scale", new Vector2(1.08f, 1.08f), 0.18f)
				.SetTrans(Tween.TransitionType.Back).SetEase(Tween.EaseType.Out);
			if (_glowHalo != null)
			{
				_giftAnimTween.Parallel().TweenProperty(_glowHalo, "scale", new Vector2(1.10f, 1.10f), 0.18f)
					.SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.Out);
			}

			float[] angles = { -11f, 12f, -15f, 15f, -9f, 7f, 0f };
			for (int i = 0; i < angles.Length; i++)
			{
				var squash = (i % 2 == 0) ? new Vector2(1.10f, 0.92f) : new Vector2(0.92f, 1.12f);
				if (i == angles.Length - 1) squash = Vector2.One;

				_giftAnimTween.TweenProperty(_openingIcon, "rotation_degrees", angles[i], 0.065f);
				_giftAnimTween.Parallel().TweenProperty(_openingIcon, "scale", squash, 0.065f);
				if (_glowHalo != null)
				{
					float haloScale = 1.10f + 0.05f * (i + 1);
					_giftAnimTween.Parallel().TweenProperty(_glowHalo, "scale", new Vector2(haloScale, haloScale), 0.065f);
				}
			}

			// Bước 2: Bung sáng mở túi
			_giftAnimTween.TweenProperty(_openingIcon, "scale", new Vector2(1.42f, 1.42f), 0.14f)
				.SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.Out);
			_giftAnimTween.Parallel().TweenProperty(_openingIcon, "modulate:a", 0f, 0.14f);
			if (_openingLabel != null)
			{
				_giftAnimTween.Parallel().TweenProperty(_openingLabel, "modulate:a", 0f, 0.12f);
			}
			if (_glowHalo != null)
			{
				_giftAnimTween.Parallel().TweenProperty(_glowHalo, "scale", new Vector2(2.1f, 2.1f), 0.16f);
				_giftAnimTween.Parallel().TweenProperty(_glowHalo, "modulate:a", 0f, 0.16f);
			}
		}

		// Bước 3: Hiện bảng phần thưởng + bung từng thẻ quà
		_giftAnimTween.TweenCallback(Callable.From(() =>
		{
			AudioManager.Instance?.PlaySfx("reward", -10f, 0f);
			if (_chestStage != null) _chestStage.Visible = false;
			if (_rewardDialog != null)
			{
				_rewardDialog.Visible = true;
				_rewardDialog.PivotOffset = _rewardDialog.Size / 2f;
				_rewardDialog.Scale = new Vector2(0.84f, 0.84f);
				_rewardDialog.Modulate = new Color(1, 1, 1, 0);

				var revealTween = CreateTween().SetParallel(true);
				revealTween.TweenProperty(_rewardDialog, "scale", Vector2.One, 0.24f)
					.SetTrans(Tween.TransitionType.Back).SetEase(Tween.EaseType.Out);
				revealTween.TweenProperty(_rewardDialog, "modulate:a", 1f, 0.18f);

				for (int i = 0; i < cardList.Count; i++)
				{
					var card = cardList[i];
					float delay = 0.08f + i * 0.11f;
					card.PivotOffset = card.CustomMinimumSize / 2f;
					revealTween.TweenProperty(card, "scale", Vector2.One, 0.28f)
						.SetDelay(delay).SetTrans(Tween.TransitionType.Back).SetEase(Tween.EaseType.Out);
					revealTween.TweenProperty(card, "modulate:a", 1f, 0.18f)
						.SetDelay(delay);
				}

				revealTween.Chain().TweenCallback(Callable.From(() => _canDismissGiftModal = true));
			}
			else
			{
				_canDismissGiftModal = true;
			}
		}));
	}

	private Control BuildGiftRewardCard(PlayerDataManager.GiftRewardEntry reward)
	{
		var panel = new PanelContainer
		{
			CustomMinimumSize = new Vector2(198, 224),
			MouseFilter = MouseFilterEnum.Ignore
		};
		panel.AddThemeStyleboxOverride("panel", MakeRoundedStyle(
			new Color(0.16f, 0.09f, 0.30f, 0.98f),
			reward.AccentColor,
			borderWidth: 2,
			radius: 14,
			padX: 12,
			padY: 14));

		var vbox = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
		vbox.AddThemeConstantOverride("separation", 10);
		vbox.Alignment = BoxContainer.AlignmentMode.Center;
		panel.AddChild(vbox);

		var iconWrap = new PanelContainer
		{
			CustomMinimumSize = new Vector2(104, 104),
			SizeFlagsHorizontal = SizeFlags.ShrinkCenter,
			MouseFilter = MouseFilterEnum.Ignore
		};
		iconWrap.AddThemeStyleboxOverride("panel", MakeRoundedStyle(
			new Color(0.09f, 0.04f, 0.18f, 0.95f),
			reward.AccentColor * new Color(1, 1, 1, 0.55f),
			borderWidth: 2,
			radius: 12,
			padX: 8,
			padY: 8));
		vbox.AddChild(iconWrap);

		var icon = new TextureRect
		{
			Texture = LoadIcon(reward.IconPath),
			Modulate = reward.IconTint,
			ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
			StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
			MouseFilter = MouseFilterEnum.Ignore
		};
		iconWrap.AddChild(icon);

		var amountLabel = new Label
		{
			Text = reward.AmountText,
			HorizontalAlignment = HorizontalAlignment.Center,
			MouseFilter = MouseFilterEnum.Ignore
		};
		amountLabel.AddThemeFontOverride("font", OrcishFont);
		amountLabel.AddThemeFontSizeOverride("font_size", 30);
		amountLabel.AddThemeColorOverride("font_color", reward.AccentColor);
		vbox.AddChild(amountLabel);

		var nameLabel = new Label
		{
			Text = reward.Name,
			HorizontalAlignment = HorizontalAlignment.Center,
			AutowrapMode = TextServer.AutowrapMode.WordSmart,
			MouseFilter = MouseFilterEnum.Ignore
		};
		nameLabel.AddThemeFontOverride("font", OrcishFont);
		nameLabel.AddThemeFontSizeOverride("font_size", 25);
		nameLabel.AddThemeColorOverride("font_color", Colors.White);
		vbox.AddChild(nameLabel);

		return panel;
	}

	public bool HandleBackRequest()
	{
		if (!Visible) return false;
		if (_giftModal != null && _giftModal.Visible)
		{
			if (_canDismissGiftModal)
			{
				CloseGiftRewardModal();
			}
			return true;
		}
		return false;
	}

	private void OnGiftBackdropInput(InputEvent @event)
	{
		if (!_canDismissGiftModal) return;
		bool isClick = @event is InputEventMouseButton mb && mb.Pressed && mb.ButtonIndex == MouseButton.Left;
		bool isTouch = @event is InputEventScreenTouch st && st.Pressed;
		if (isClick || isTouch)
		{
			_giftBackdrop?.AcceptEvent();
			CloseGiftRewardModal();
		}
	}

	private void CloseGiftRewardModal()
	{
		if (_giftModal == null || !_giftModal.Visible) return;
		_canDismissGiftModal = false;

		_giftAnimTween?.Kill();
		_giftAnimTween = CreateTween().SetParallel(true);
		if (_giftBackdrop != null)
		{
			_giftAnimTween.TweenProperty(_giftBackdrop, "modulate:a", 0f, 0.16f);
		}
		if (_rewardDialog != null && _rewardDialog.Visible)
		{
			_rewardDialog.PivotOffset = _rewardDialog.Size / 2f;
			_giftAnimTween.TweenProperty(_rewardDialog, "scale", new Vector2(0.88f, 0.88f), 0.15f);
			_giftAnimTween.TweenProperty(_rewardDialog, "modulate:a", 0f, 0.15f);
		}
		_giftAnimTween.Chain().TweenCallback(Callable.From(() => _giftModal.Visible = false));
	}

	private void OnEmptyActionPressed()
	{
		if (_currentCategory == BagCategory.GiftBags)
		{
			EmitSignal(SignalName.GoToEventsRequested);
		}
		else
		{
			EmitSignal(SignalName.GoToShopRequested, 1);
		}
	}

	private Texture2D LoadIcon(string path)
	{
		if (string.IsNullOrEmpty(path)) return null;
		if (path.StartsWith(RemoteAssetCache.RemotePrefix, System.StringComparison.Ordinal))
			return RemoteAssetCache.LoadTexture(path);
		if (_iconCache.TryGetValue(path, out var cached)) return cached;
		var tex = RemoteAssetCache.LoadTexture(path);
		_iconCache[path] = tex;
		return tex;
	}
}
