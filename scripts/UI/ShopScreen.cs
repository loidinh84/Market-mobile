using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Godot;
using MarketMobile.Core;
using MarketMobile.Utils;

namespace MarketMobile.UI;

public partial class ShopScreen : Control
{
	private enum ShopTab
	{
		Characters = 0,
		Items = 1,
		Skins = 2,
		Market = 3
	}

	private enum ShopEntryKind
	{
		Character,
		ConsumableItem,
		Skin,
		MarketTrade
	}

	private sealed class ShopEntry
	{
		public string Id { get; init; }
		public ShopTab Tab { get; init; }
		public ShopEntryKind Kind { get; init; }
		public string Name { get; init; }
		public string Tag { get; init; }
		public string Summary { get; init; }
		public string Description { get; init; }
		public int Price { get; init; }
		public string BadgeText { get; init; }
		public CurrencyType Currency { get; init; } = CurrencyType.Gold;
		public int AltPrice { get; init; } = 0;
		public CurrencyType AltCurrency { get; init; } = CurrencyType.Rau;
		public string IconPath { get; init; }
		public Color IconTint { get; init; } = Colors.White;
		public int CharacterId { get; init; } = -1;
		public MarketTradeListing MarketListing { get; init; }
	}

	// Danh mục vật phẩm và trang phục dùng chung được định nghĩa tại GameCatalog.cs

	[ExportGroup("Card Prefabs")]
	[Export] private PackedScene _characterCardScene;
	[Export] private PackedScene _skinCardScene;
	[Export] private PackedScene _compactCardScene;
	[Export] private PackedScene _marketCardScene;
	[Export] private PackedScene _priceButtonScene;

	private PlayerDataManager _data;
	private CoinBar _coinBar;
	private CoinBar _rauBar;

	private enum ActionPillVariant
	{
		Gold,
		Cabbage,
		Owned,
		CancelRed
	}

	private Button[] _tabButtons;
	private Control _marketToolbar;
	private Button _postTradeBtn;
	private ScrollContainer _cardsScroll;
	private GridContainer _cardsGrid;

	private StyleBox _styleTabActive;
	private StyleBox _styleTabInactive;
	private StyleBox _styleTabHover;
	private StyleBox _styleTabFocusEmpty;
	private StyleBoxFlat _styleBadgeOwned;
	private StyleBoxFlat _styleBadgeQty;

	private Texture2D _cardUnlockedTex;
	private Texture2D _cardLockedTex;
	private StyleBoxTexture _ribbonUnlockedStyle;
	private StyleBoxTexture _ribbonLockedStyle;
	private StyleBoxTexture _iconFrameBronzeStyle;
	private StyleBoxTexture _iconFrameGreenStyle;
	private StyleBoxTexture _iconFramePurpleStyle;
	private StyleBoxTexture _pillGoldStyle;
	private StyleBoxTexture _pillCabbageStyle;
	private StyleBoxTexture _pillOwnedStyle;
	private StyleBox _pillCancelRedStyle;

	private Texture2D _goldIconTexture;
	private Texture2D _rauIconTexture;
	private Texture2D _shopCoinIconTex;
	private Texture2D _shopCabbageIconTex;
	private Texture2D _shopCheckIconTex;
	private Texture2D _lockIconTexture;
	private readonly Dictionary<string, Texture2D> _iconCache = new();

	private Control _toastBanner;
	private Label _toastLabel;
	private Tween _toastTween;

	// Buy / Trade Confirm Modal
	private Control _buyModal;
	private Control _buyDialogBox;
	private Control _buyBackdrop;
	private Label _buyModalTitle;
	private Button _buyCloseBtn;
	private TextureRect _buyPreviewTexture;
	private Label _buyItemName;
	private Label _buyItemTag;
	private Label _buyItemDesc;
	private Control _buyQuantityRow;
	private Button _buyQtyMinusBtn;
	private Label _buyQtyValueLabel;
	private Button _buyQtyPlusBtn;
	private Label _buyPriceTitle;
	private TextureRect _buyPriceCurrencyIcon;
	private Label _buyPriceLabel;
	private Label _buyBalanceLabel;
	private Button _buyCancelBtn;
	private Button _buyConfirmBtn;
	private Tween _buyModalTween;

	// Insufficient Funds / Items Modal
	private Control _failModal;
	private Control _failDialogBox;
	private Control _failBackdrop;
	private Label _failTitleLabel;
	private Button _failCloseBtn;
	private Label _failMessageLabel;
	private Label _failCostLabel;
	private Label _failCostValue;
	private Label _failCurrentValue;
	private Label _failMissingValue;
	private Button _failCloseModalBtn;
	private Button _failActionBtn;
	private Tween _failModalTween;
	private ShopTab _failRedirectTab = ShopTab.Items;

	// Post Trade Modal (Chợ phiên)
	private Control _postModal;
	private Control _postDialogBox;
	private Control _postBackdrop;
	private Button _postCloseBtn;
	private Label _offerTitleLabel;
	private OptionButton _offerItemOption;
	private Button _offerMinusBtn;
	private Label _offerQtyLabel;
	private Button _offerPlusBtn;
	private Label _wantTitleLabel;
	private OptionButton _wantOption;
	private Button _wantMinusBtn;
	private Label _wantAmountLabel;
	private Button _wantPlusBtn;
	private Button _postCancelBtn;
	private Button _postPublishBtn;
	private Tween _postModalTween;

	private readonly List<string> _offerItemIds = new();
	private readonly List<(TradeAssetType Type, string ItemId, string Label)> _wantTargets = new();
	private int _postOfferQty = 1;
	private int _postWantAmount = 200;
	private readonly List<MarketTradeListing> _serverMarketListings = new();
	private bool _isLoadingServerMarket = false;
	private bool _isMarketActionBusy = false;

	private static int _rememberedTabIndex = 0;

	private readonly Dictionary<Control, Vector2> _modalBaseScales = new();
	private StyleBox _iconBadgeGoldStyle;
	private StyleBox _iconBadgeRauStyle;
	private StyleBox _iconBadgeOwnedStyle;
	private ShopTab _currentTab = ShopTab.Characters;
	private ShopEntry _pendingEntry;
	private int _pendingQuantity = 1;
	private CurrencyType _pendingUnlockCurrency = CurrencyType.Gold;
	private int _pendingUnlockPrice = 0;
	private bool _isPurchaseBusy = false;
	private LeftSidebar _shellSidebar;

	/// <summary>
	/// Cấu hình ShopScreen khi được nhúng trong Persistent Shell (lobby_screen):
	/// ẩn sidebar cục bộ, ẩn background trùng và đưa toast/modal lên overlay host dùng chung.
	/// </summary>
	public void ConfigureEmbeddedInShell(LeftSidebar shellSidebar, Control modalHost)
	{
		_shellSidebar = shellSidebar;
		MouseFilter = MouseFilterEnum.Ignore;

		var embeddedSidebar = GetNodeOrNull<LeftSidebar>("LeftSidebar");
		embeddedSidebar?.DisableAsEmbedded();

		var dupBg = GetNodeOrNull<Control>("Background");
		if (dupBg != null) dupBg.Visible = false;

		if (modalHost != null)
		{
			if (_toastBanner != null && _toastBanner.GetParent() != modalHost)
				_toastBanner.Reparent(modalHost, keepGlobalTransform: false);

			if (_buyModal != null && _buyModal.GetParent() != modalHost)
				_buyModal.Reparent(modalHost, keepGlobalTransform: false);

			if (_failModal != null && _failModal.GetParent() != modalHost)
				_failModal.Reparent(modalHost, keepGlobalTransform: false);

			if (_postModal != null && _postModal.GetParent() != modalHost)
				_postModal.Reparent(modalHost, keepGlobalTransform: false);
		}
	}

	/// <summary>
	/// Áp dụng lề vùng an toàn (camera đục lỗ / tai thỏ) riêng cho panel cửa hàng và thanh tiền tệ,
	/// giữ gốc ShopScreen phủ kín toàn màn hình.
	/// </summary>
	public void ApplyShellSafeArea(float leftInset, float rightInset)
	{
		var shopPanel = GetNodeOrNull<Control>("ShopPanel");
		if (shopPanel != null)
		{
			shopPanel.OffsetLeft = 374f + leftInset;
			shopPanel.OffsetRight = -36f - rightInset;
		}
		var currencies = GetNodeOrNull<Control>("CurrenciesHBox");
		if (currencies != null)
		{
			currencies.OffsetLeft = -846f - rightInset;
			currencies.OffsetRight = -44f - rightInset;
		}
	}

	/// <summary>
	/// Đồng bộ tab đích (nếu có PendingShopTabIndex) và làm mới dữ liệu khi chuyển sang tab Cửa hàng.
	/// </summary>
	public void OnActivatedInShell()
	{
		if (_data != null)
		{
			_coinBar?.SetCoins(_data.Coins, animate: false);
			_rauBar?.SetCoins(_data.Rau, animate: false);
		}

		int targetTab = _data != null ? _data.ConsumePendingShopTabIndex((int)_currentTab) : (int)_currentTab;
		if (targetTab < 0 || targetTab >= _tabButtons.Length) targetTab = 0;

		SwitchTab((ShopTab)targetTab, animate: false);
	}

	/// <summary>
	/// Xử lý nút Back trên Android khi đang ở tab Cửa hàng (ưu tiên đóng modal con đang mở).
	/// </summary>
	public bool HandleBackRequest()
	{
		if (!Visible) return false;
		if (_postModal != null && _postModal.Visible)
		{
			ClosePostTradeModal();
			return true;
		}
		if (_failModal != null && _failModal.Visible)
		{
			CloseFailModal();
			return true;
		}
		if (_buyModal != null && _buyModal.Visible)
		{
			CloseBuyModal();
			return true;
		}
		return false;
	}

	/// <summary>
	/// Ẩn nhanh modal/toast khi rời tab Cửa hàng.
	/// </summary>
	public void OnDeactivatedInShell()
	{
		_toastTween?.Kill();
		_buyModalTween?.Kill();
		_failModalTween?.Kill();
		_postModalTween?.Kill();
		if (_toastBanner != null) _toastBanner.Visible = false;
		if (_buyModal != null) _buyModal.Visible = false;
		if (_failModal != null) _failModal.Visible = false;
		if (_postModal != null) _postModal.Visible = false;
	}

	private static readonly Color ColorActiveText = new(1f, 0.99f, 0.93f, 1f);
	private static readonly Color ColorActiveGoldOutline = new(0.32f, 0.14f, 0.02f, 0.95f);
	private static readonly Color ColorInactiveText = new(0.95f, 0.98f, 0.97f, 0.96f);
	private static readonly Color ColorInactiveTealOutline = new(0.03f, 0.16f, 0.22f, 0.92f);
	private static readonly Color ColorCurrencyText = new(0.28f, 0.14f, 0.05f, 1f);
	private static readonly Color ColorGoldText = new(1f, 0.85f, 0.2f, 1f);
	private static readonly Color ColorRauText = new(0.45f, 0.95f, 0.55f, 1f);
	private static readonly Color ColorErrorText = new(1f, 0.42f, 0.42f, 1f);
	private static readonly Color ColorMutedText = new(0.80f, 0.75f, 0.92f, 1f);
	private static readonly Color ColorModalGoldText = new(0.76f, 0.42f, 0.0f, 1f);
	private static readonly Color ColorModalRauText = new(0.10f, 0.48f, 0.18f, 1f);
	private static readonly Color ColorModalErrorText = new(0.76f, 0.14f, 0.14f, 1f);
	private static readonly Color ColorModalMutedText = new(0.42f, 0.28f, 0.16f, 1f);

	public override void _Ready()
	{
		_data = PlayerDataManager.Instance ?? GetNodeOrNull<PlayerDataManager>("/root/PlayerDataManager");

		_goldIconTexture = GD.Load<Texture2D>("res://assets/sprites/icons/coin.png");
		_rauIconTexture = GD.Load<Texture2D>("res://assets/sprites/icons/rau.png");
		// Dùng trực tiếp icon coin.png & rau.png tự do (không khung bọc) đồng bộ với thanh tài nguyên trên cùng
		_shopCoinIconTex = _goldIconTexture;
		_shopCabbageIconTex = _rauIconTexture;
		_shopCheckIconTex = GD.Load<Texture2D>("res://assets/sprites/ui/shop_ui/icons/icon_check_owned.png");
		_lockIconTexture = GD.Load<Texture2D>("res://assets/sprites/ui/character_ui/icons/icon_slot_lock.png");

		_cardUnlockedTex = GD.Load<Texture2D>("res://assets/sprites/ui/shop_ui/cards/card_shop_unlocked.png");
		_cardLockedTex = GD.Load<Texture2D>("res://assets/sprites/ui/shop_ui/cards/card_shop_locked.png");

		_characterCardScene ??= GD.Load<PackedScene>("res://prefabs/ui/shop_character_card.tscn");
		_skinCardScene ??= GD.Load<PackedScene>("res://prefabs/ui/shop_skin_card.tscn");
		_compactCardScene ??= GD.Load<PackedScene>("res://prefabs/ui/shop_compact_card.tscn");
		_marketCardScene ??= GD.Load<PackedScene>("res://prefabs/ui/shop_market_card.tscn");
		_priceButtonScene ??= GD.Load<PackedScene>("res://prefabs/ui/shop_price_button.tscn");

		InitializeStyles();
		BindNodes();
		BindSignals();

		if (_data != null)
		{
			_coinBar?.SetCoins(_data.Coins, animate: false);
			_rauBar?.SetCoins(_data.Rau, animate: false);
			_data.CurrenciesChanged += OnSharedCurrenciesChanged;
			_data.InventoryChanged += OnInventoryChanged;
			_data.SelectedCharacterChanged += OnSelectedCharacterChanged;
		}

		int initialTab = _data != null ? _data.ConsumePendingShopTabIndex(_rememberedTabIndex) : _rememberedTabIndex;
		if (initialTab < 0 || initialTab >= _tabButtons.Length) initialTab = 0;

		UIButtonHelper.AttachToAllButtons(this);
		MobileUiHelper.AttachElasticOverscroll(_cardsScroll, 104f, OnShopPullRefreshAsync);
		SwitchTab((ShopTab)initialTab, animate: false);
	}

	private async Task OnShopPullRefreshAsync()
	{
		if (_data == null || !_data.IsOnlineSession || ApiClient.Instance == null)
		{
			RebuildGrid(animate: false);
			return;
		}
		if (_currentTab == ShopTab.Market)
		{
			await LoadServerMarketListingsAsync();
		}
		else
		{
			await RefreshProfileFromServerAsync();
			if (IsInstanceValid(this) && IsInsideTree())
			{
				RebuildGrid(animate: false);
			}
		}
	}

	public override void _ExitTree()
	{
		if (_data != null)
		{
			_data.CurrenciesChanged -= OnSharedCurrenciesChanged;
			_data.InventoryChanged -= OnInventoryChanged;
			_data.SelectedCharacterChanged -= OnSelectedCharacterChanged;
		}
	}

	private void InitializeStyles()
	{
		_styleBadgeOwned = CreatePillStyle(new Color(0.12f, 0.46f, 0.26f, 0.94f), new Color(0.38f, 0.90f, 0.58f, 0.90f));
		_styleBadgeQty = CreatePillStyle(new Color(0.05f, 0.24f, 0.30f, 0.94f), new Color(0.92f, 0.78f, 0.42f, 0.90f));

		_ribbonUnlockedStyle = CreateTextureStyle(
			"res://assets/sprites/ui/shop_ui/ribbons_buttons/ribbon_nameplate_unlocked.png",
			contentLeft: 34, contentTop: 8, contentRight: 34, contentBottom: 18);
		_ribbonLockedStyle = CreateTextureStyle(
			"res://assets/sprites/ui/shop_ui/ribbons_buttons/ribbon_nameplate_locked.png",
			contentLeft: 34, contentTop: 8, contentRight: 34, contentBottom: 18);

		_iconFrameBronzeStyle = CreateTextureStyle(
			"res://assets/sprites/ui/shop_ui/icon_frames/frame_icon_bronze.png",
			contentLeft: 16, contentTop: 16, contentRight: 16, contentBottom: 16);
		_iconFrameGreenStyle = CreateTextureStyle(
			"res://assets/sprites/ui/shop_ui/icon_frames/frame_icon_green.png",
			contentLeft: 22, contentTop: 22, contentRight: 22, contentBottom: 22);
		_iconFramePurpleStyle = CreateTextureStyle(
			"res://assets/sprites/ui/shop_ui/icon_frames/frame_icon_purple.png",
			contentLeft: 22, contentTop: 22, contentRight: 22, contentBottom: 22);

		// Thiết kế nút giá tương phản cao, 3-slice ngang (Top/Bottom = 0) để viền vát lục giác sắc nét không bị mờ/méo:
		// - Mua bằng Vàng (icon vàng sáng) → nền Xanh Ngọc Đậm viền vàng kim (btn_badge_teal)
		// - Mua bằng Rau (icon xanh tươi)  → nền Hổ Phách Đồng ấm viền vàng (btn_badge_amber)
		_pillGoldStyle = CreateTextureStyle(
			"res://assets/sprites/ui/inventory_ui/tabs_buttons/btn_badge_teal.png",
			texMarginLeft: 38, texMarginTop: 0, texMarginRight: 38, texMarginBottom: 0);
		_pillCabbageStyle = CreateTextureStyle(
			"res://assets/sprites/ui/inventory_ui/tabs_buttons/btn_badge_amber.png",
			texMarginLeft: 38, texMarginTop: 0, texMarginRight: 38, texMarginBottom: 0);
		_pillOwnedStyle = CreateTextureStyle(
			"res://assets/sprites/ui/shop_ui/ribbons_buttons/badge_owned_bg.png",
			texMarginLeft: 26, texMarginTop: 0, texMarginRight: 26, texMarginBottom: 0);

		var emptyBadge = new StyleBoxEmpty();
		_iconBadgeGoldStyle = emptyBadge;
		_iconBadgeRauStyle = emptyBadge;
		_iconBadgeOwnedStyle = emptyBadge;

		_pillCancelRedStyle = CreateTextureStyle(
			"res://assets/sprites/ui/inventory_ui/tabs_buttons/btn_badge_red.png",
			texMarginLeft: 38, texMarginTop: 0, texMarginRight: 38, texMarginBottom: 0);
	}

	private static StyleBoxTexture CreateTextureStyle(
		string texturePath,
		float contentLeft = 0f,
		float contentTop = 0f,
		float contentRight = 0f,
		float contentBottom = 0f,
		float texMarginLeft = 0f,
		float texMarginTop = 0f,
		float texMarginRight = 0f,
		float texMarginBottom = 0f) => new()
	{
		Texture = GD.Load<Texture2D>(texturePath),
		ContentMarginLeft = contentLeft,
		ContentMarginTop = contentTop,
		ContentMarginRight = contentRight,
		ContentMarginBottom = contentBottom,
		TextureMarginLeft = texMarginLeft,
		TextureMarginTop = texMarginTop,
		TextureMarginRight = texMarginRight,
		TextureMarginBottom = texMarginBottom
	};

	private static StyleBoxFlat CreatePillStyle(Color bg, Color border) => new()
	{
		BgColor = bg,
		BorderColor = border,
		BorderWidthLeft = 1,
		BorderWidthTop = 1,
		BorderWidthRight = 1,
		BorderWidthBottom = 1,
		CornerRadiusTopLeft = 6,
		CornerRadiusTopRight = 6,
		CornerRadiusBottomRight = 6,
		CornerRadiusBottomLeft = 6,
		ContentMarginLeft = 12,
		ContentMarginTop = 4,
		ContentMarginRight = 12,
		ContentMarginBottom = 4
	};

	private void BindNodes()
	{
		_coinBar = GetNodeOrNull<CoinBar>("CurrenciesHBox/CoinBar");
		_rauBar = GetNodeOrNull<CoinBar>("CurrenciesHBox/RauBar");

		_tabButtons = new[]
		{
			GetNodeOrNull<Button>("ShopPanel/MainVBox/TabsHeader/TabsMargin/SubTabsHBox/TabChars"),
			GetNodeOrNull<Button>("ShopPanel/MainVBox/TabsHeader/TabsMargin/SubTabsHBox/TabItems"),
			GetNodeOrNull<Button>("ShopPanel/MainVBox/TabsHeader/TabsMargin/SubTabsHBox/TabSkins"),
			GetNodeOrNull<Button>("ShopPanel/MainVBox/TabsHeader/TabsMargin/SubTabsHBox/TabMarket")
		};

		if (_tabButtons[0] != null) _styleTabActive = _tabButtons[0].GetThemeStylebox("normal");
		if (_tabButtons[1] != null)
		{
			_styleTabInactive = _tabButtons[1].GetThemeStylebox("normal");
			_styleTabHover = _tabButtons[1].GetThemeStylebox("hover");
		}
		_styleTabHover ??= _styleTabInactive;
		_styleTabFocusEmpty = new StyleBoxEmpty();

		if (GameCatalog.IsSkinsFeatureLocked && _tabButtons[(int)ShopTab.Skins] is Button skinsTabBtn)
		{
			skinsTabBtn.Icon = null;
			MobileUiHelper.AttachFloatingLockBadge(
				skinsTabBtn,
				new Vector2(38f, 48f),
				new Vector2(-2f, -12f),
				rotation: -0.15f,
				zIndex: 0);
		}

		_marketToolbar = GetNodeOrNull<Control>("ShopPanel/MainVBox/BodyMargin/BodyArea/MarketToolbarMargin");
		_postTradeBtn = GetNodeOrNull<Button>("ShopPanel/MainVBox/TabsHeader/TabsMargin/SubTabsHBox/PostTradeBtn");
		_cardsScroll = GetNodeOrNull<ScrollContainer>("ShopPanel/MainVBox/BodyMargin/BodyArea/CardsScroll");
		_cardsGrid = GetNodeOrNull<GridContainer>("ShopPanel/MainVBox/BodyMargin/BodyArea/CardsScroll/CardsHost/CardsGrid");

		_toastBanner = GetNodeOrNull<Control>("ToastBanner");
		_toastLabel = GetNodeOrNull<Label>("ToastBanner/ToastLabel");
		if (_toastBanner != null) _toastBanner.Visible = false;

		// Buy / Trade Confirm Modal
		_buyModal = GetNodeOrNull<Control>("BuyConfirmModal");
		_buyBackdrop = GetNodeOrNull<Control>("BuyConfirmModal/Backdrop");
		_buyDialogBox = GetNodeOrNull<Control>("BuyConfirmModal/Center/DialogBox");
		_buyModalTitle = GetNodeOrNull<Label>("BuyConfirmModal/Center/DialogBox/TitleLabel");
		_buyCloseBtn = GetNodeOrNull<Button>("BuyConfirmModal/Center/DialogBox/CloseBtn");
		_buyPreviewTexture = GetNodeOrNull<TextureRect>("BuyConfirmModal/Center/DialogBox/PreviewBox/ItemTexture");
		_buyItemName = GetNodeOrNull<Label>("BuyConfirmModal/Center/DialogBox/InfoVBox/ItemName");
		_buyItemTag = GetNodeOrNull<Label>("BuyConfirmModal/Center/DialogBox/InfoVBox/ItemTag");
		_buyItemDesc = GetNodeOrNull<Label>("BuyConfirmModal/Center/DialogBox/InfoVBox/ItemDesc");
		_buyQuantityRow = GetNodeOrNull<Control>("BuyConfirmModal/Center/DialogBox/MiddleVBox/QuantityRow");
		_buyQtyMinusBtn = GetNodeOrNull<Button>("BuyConfirmModal/Center/DialogBox/MiddleVBox/QuantityRow/MinusBtn");
		_buyQtyValueLabel = GetNodeOrNull<Label>("BuyConfirmModal/Center/DialogBox/MiddleVBox/QuantityRow/QtyValueLabel");
		_buyQtyPlusBtn = GetNodeOrNull<Button>("BuyConfirmModal/Center/DialogBox/MiddleVBox/QuantityRow/PlusBtn");
		_buyPriceTitle = GetNodeOrNull<Label>("BuyConfirmModal/Center/DialogBox/MiddleVBox/PriceHBox/PriceTitle");
		_buyPriceCurrencyIcon = GetNodeOrNull<TextureRect>("BuyConfirmModal/Center/DialogBox/MiddleVBox/PriceHBox/CurrencyIcon");
		_buyPriceLabel = GetNodeOrNull<Label>("BuyConfirmModal/Center/DialogBox/MiddleVBox/PriceHBox/PriceLabel");
		_buyBalanceLabel = GetNodeOrNull<Label>("BuyConfirmModal/Center/DialogBox/MiddleVBox/BalanceLabel");
		_buyCancelBtn = GetNodeOrNull<Button>("BuyConfirmModal/Center/DialogBox/ActionsHBox/CancelBtn");
		_buyConfirmBtn = GetNodeOrNull<Button>("BuyConfirmModal/Center/DialogBox/ActionsHBox/BuyBtn");
		if (_buyModal != null) _buyModal.Visible = false;

		// Insufficient Modal
		_failModal = GetNodeOrNull<Control>("InsufficientFundsModal");
		_failBackdrop = GetNodeOrNull<Control>("InsufficientFundsModal/Backdrop");
		_failDialogBox = GetNodeOrNull<Control>("InsufficientFundsModal/Center/DialogBox");
		_failTitleLabel = GetNodeOrNull<Label>("InsufficientFundsModal/Center/DialogBox/DialogVBox/HeaderHBox/TitleLabel");
		_failCloseBtn = GetNodeOrNull<Button>("InsufficientFundsModal/Center/DialogBox/DialogVBox/HeaderHBox/CloseBtn");
		_failMessageLabel = GetNodeOrNull<Label>("InsufficientFundsModal/Center/DialogBox/DialogVBox/MessageLabel");
		_failCostLabel = GetNodeOrNull<Label>("InsufficientFundsModal/Center/DialogBox/DialogVBox/DetailBox/DetailVBox/CostRow/Label");
		_failCostValue = GetNodeOrNull<Label>("InsufficientFundsModal/Center/DialogBox/DialogVBox/DetailBox/DetailVBox/CostRow/Value");
		_failCurrentValue = GetNodeOrNull<Label>("InsufficientFundsModal/Center/DialogBox/DialogVBox/DetailBox/DetailVBox/CurrentRow/Value");
		_failMissingValue = GetNodeOrNull<Label>("InsufficientFundsModal/Center/DialogBox/DialogVBox/DetailBox/DetailVBox/MissingRow/Value");
		_failCloseModalBtn = GetNodeOrNull<Button>("InsufficientFundsModal/Center/DialogBox/DialogVBox/ActionsHBox/CloseModalBtn");
		_failActionBtn = GetNodeOrNull<Button>("InsufficientFundsModal/Center/DialogBox/DialogVBox/ActionsHBox/ActionBtn");
		if (_failModal != null) _failModal.Visible = false;

		// Post Trade Modal
		_postModal = GetNodeOrNull<Control>("PostTradeModal");
		_postBackdrop = GetNodeOrNull<Control>("PostTradeModal/Backdrop");
		_postDialogBox = GetNodeOrNull<Control>("PostTradeModal/Center/DialogBox");
		_postCloseBtn = GetNodeOrNull<Button>("PostTradeModal/Center/DialogBox/DialogVBox/HeaderHBox/CloseBtn");
		_offerTitleLabel = GetNodeOrNull<Label>("PostTradeModal/Center/DialogBox/DialogVBox/OfferBox/OfferVBox/OfferTitle");
		_offerItemOption = GetNodeOrNull<OptionButton>("PostTradeModal/Center/DialogBox/DialogVBox/OfferBox/OfferVBox/OfferRow/OfferItemOption");
		_offerMinusBtn = GetNodeOrNull<Button>("PostTradeModal/Center/DialogBox/DialogVBox/OfferBox/OfferVBox/OfferRow/OfferMinusBtn");
		_offerQtyLabel = GetNodeOrNull<Label>("PostTradeModal/Center/DialogBox/DialogVBox/OfferBox/OfferVBox/OfferRow/OfferQtyLabel");
		_offerPlusBtn = GetNodeOrNull<Button>("PostTradeModal/Center/DialogBox/DialogVBox/OfferBox/OfferVBox/OfferRow/OfferPlusBtn");
		_wantTitleLabel = GetNodeOrNull<Label>("PostTradeModal/Center/DialogBox/DialogVBox/WantBox/WantVBox/WantTitle");
		_wantOption = GetNodeOrNull<OptionButton>("PostTradeModal/Center/DialogBox/DialogVBox/WantBox/WantVBox/WantRow/WantOption");
		_wantMinusBtn = GetNodeOrNull<Button>("PostTradeModal/Center/DialogBox/DialogVBox/WantBox/WantVBox/WantRow/WantMinusBtn");
		_wantAmountLabel = GetNodeOrNull<Label>("PostTradeModal/Center/DialogBox/DialogVBox/WantBox/WantVBox/WantRow/WantAmountLabel");
		_wantPlusBtn = GetNodeOrNull<Button>("PostTradeModal/Center/DialogBox/DialogVBox/WantBox/WantVBox/WantRow/WantPlusBtn");
		_postCancelBtn = GetNodeOrNull<Button>("PostTradeModal/Center/DialogBox/DialogVBox/ActionsHBox/CancelBtn");
		_postPublishBtn = GetNodeOrNull<Button>("PostTradeModal/Center/DialogBox/DialogVBox/ActionsHBox/PublishBtn");
		if (_postModal != null) _postModal.Visible = false;

		ConfigureOptionDropdown(_offerItemOption);
		ConfigureOptionDropdown(_wantOption);
	}

	private static void ConfigureOptionDropdown(OptionButton option)
	{
		if (option == null) return;

		option.AddThemeConstantOverride("arrow_margin", 16);
		option.AddThemeConstantOverride("h_separation", 12);

		var popup = option.GetPopup();
		if (popup == null) return;

		popup.TransparentBg = true;

		var panelStyle = new StyleBoxFlat
		{
			BgColor = new Color(0.03f, 0.16f, 0.21f, 0.98f),
			BorderColor = new Color(0.92f, 0.78f, 0.40f, 0.90f),
			BorderWidthLeft = 2,
			BorderWidthTop = 2,
			BorderWidthRight = 2,
			BorderWidthBottom = 2,
			CornerRadiusTopLeft = 12,
			CornerRadiusTopRight = 12,
			CornerRadiusBottomRight = 12,
			CornerRadiusBottomLeft = 12,
			ContentMarginLeft = 8,
			ContentMarginTop = 8,
			ContentMarginRight = 8,
			ContentMarginBottom = 8,
			ShadowColor = new Color(0f, 0f, 0f, 0.45f),
			ShadowSize = 8
		};

		var hoverStyle = new StyleBoxFlat
		{
			BgColor = new Color(0.08f, 0.32f, 0.39f, 0.96f),
			BorderColor = new Color(0.98f, 0.84f, 0.44f, 0.90f),
			BorderWidthLeft = 1,
			BorderWidthTop = 1,
			BorderWidthRight = 1,
			BorderWidthBottom = 1,
			CornerRadiusTopLeft = 8,
			CornerRadiusTopRight = 8,
			CornerRadiusBottomRight = 8,
			CornerRadiusBottomLeft = 8,
			ContentMarginLeft = 12,
			ContentMarginTop = 6,
			ContentMarginRight = 12,
			ContentMarginBottom = 6
		};

		popup.AddThemeStyleboxOverride("panel", panelStyle);
		popup.AddThemeStyleboxOverride("hover", hoverStyle);
		popup.AddThemeColorOverride("font_color", Colors.White);
		popup.AddThemeColorOverride("font_hover_color", new Color(1f, 0.90f, 0.45f, 1f));
		popup.AddThemeFontSizeOverride("font_size", 26);
		popup.AddThemeConstantOverride("v_separation", 12);
		popup.AddThemeConstantOverride("item_start_padding", 14);
		popup.AddThemeConstantOverride("item_end_padding", 14);
		popup.MaxSize = new Vector2I(540, 360);

		option.Pressed += () =>
		{
			popup.MinSize = new Vector2I(Mathf.Max(220, Mathf.RoundToInt(option.Size.X)), 0);
		};
	}

	private static void StripDropdownRadioCircles(OptionButton option)
	{
		var popup = option?.GetPopup();
		if (popup == null) return;

		for (int i = 0; i < popup.ItemCount; i++)
		{
			popup.SetItemAsRadioCheckable(i, false);
		}
	}

	private void BindSignals()
	{
		for (int i = 0; i < _tabButtons.Length; i++)
		{
			int tabIdx = i;
			if (_tabButtons[i] != null)
			{
				_tabButtons[i].Pressed += () => SwitchTab((ShopTab)tabIdx);
			}
		}

		if (_postTradeBtn != null) _postTradeBtn.Pressed += OpenPostTradeModal;

		if (_buyCloseBtn != null) _buyCloseBtn.Pressed += CloseBuyModal;
		if (_buyCancelBtn != null) _buyCancelBtn.Pressed += CloseBuyModal;
		if (_buyConfirmBtn != null) _buyConfirmBtn.Pressed += ConfirmPendingPurchase;
		MobileUiHelper.AttachHoldRepeat(_buyQtyMinusBtn, () => ChangePendingQuantity(-1));
		MobileUiHelper.AttachHoldRepeat(_buyQtyPlusBtn, () => ChangePendingQuantity(1));
		ConfigureModalOutsideClick(_buyModal, _buyBackdrop, _buyDialogBox, CloseBuyModal);

		if (_failCloseBtn != null) _failCloseBtn.Pressed += CloseFailModal;
		if (_failCloseModalBtn != null) _failCloseModalBtn.Pressed += CloseFailModal;
		if (_failActionBtn != null) _failActionBtn.Pressed += OnGoToRedirectTabClicked;
		ConfigureModalOutsideClick(_failModal, _failBackdrop, _failDialogBox, CloseFailModal);

		if (_postCloseBtn != null) _postCloseBtn.Pressed += ClosePostTradeModal;
		if (_postCancelBtn != null) _postCancelBtn.Pressed += ClosePostTradeModal;
		if (_postPublishBtn != null) _postPublishBtn.Pressed += PublishPlayerTrade;
		if (_offerItemOption != null) _offerItemOption.ItemSelected += (_) => ResetPostOfferQty();
		MobileUiHelper.AttachHoldRepeat(_offerMinusBtn, () => AdjustPostOfferQty(-1));
		MobileUiHelper.AttachHoldRepeat(_offerPlusBtn, () => AdjustPostOfferQty(1));
		if (_wantOption != null) _wantOption.ItemSelected += (_) => ResetPostWantAmount();
		MobileUiHelper.AttachHoldRepeat(_wantMinusBtn, () => AdjustPostWantAmount(-1));
		MobileUiHelper.AttachHoldRepeat(_wantPlusBtn, () => AdjustPostWantAmount(1));
		ConfigureModalOutsideClick(_postModal, _postBackdrop, _postDialogBox, ClosePostTradeModal);
	}

	private static void ConfigureModalOutsideClick(Control modalRoot, Control backdrop, Control dialogBox, Action onDismiss)
	{
		if (modalRoot == null) return;

		var center = modalRoot.GetNodeOrNull<Control>("Center");
		if (center != null) center.MouseFilter = MouseFilterEnum.Ignore;
		if (dialogBox != null) dialogBox.MouseFilter = MouseFilterEnum.Stop;

		if (backdrop == null) return;
		backdrop.MouseFilter = MouseFilterEnum.Stop;
		backdrop.GuiInput += (InputEvent @event) =>
		{
			bool isLeftClick = @event is InputEventMouseButton mb && mb.Pressed && mb.ButtonIndex == MouseButton.Left;
			bool isTouch = @event is InputEventScreenTouch st && st.Pressed;
			if (isLeftClick || isTouch)
			{
				backdrop.AcceptEvent();
				onDismiss?.Invoke();
			}
		};
	}

	private void SwitchTab(ShopTab tab, bool animate = true)
	{
		_currentTab = tab;
		_rememberedTabIndex = (int)tab;

		for (int i = 0; i < _tabButtons.Length; i++)
		{
			var btn = _tabButtons[i];
			if (btn == null) continue;

			bool isActive = i == (int)tab;
			var color = isActive ? ColorActiveText : ColorInactiveText;
			var outlineColor = isActive ? ColorActiveGoldOutline : ColorInactiveTealOutline;

			if (isActive && _styleTabActive != null)
			{
				btn.AddThemeStyleboxOverride("normal", _styleTabActive);
				btn.AddThemeStyleboxOverride("pressed", _styleTabActive);
				btn.AddThemeStyleboxOverride("hover", _styleTabActive);
				btn.AddThemeStyleboxOverride("hover_pressed", _styleTabActive);
			}
			else if (_styleTabInactive != null)
			{
				btn.AddThemeStyleboxOverride("normal", _styleTabInactive);
				btn.AddThemeStyleboxOverride("hover", _styleTabHover ?? _styleTabInactive);
				btn.AddThemeStyleboxOverride("pressed", _styleTabActive ?? _styleTabInactive);
				btn.AddThemeStyleboxOverride("hover_pressed", _styleTabActive ?? _styleTabInactive);
			}

			if (_styleTabFocusEmpty != null)
			{
				btn.AddThemeStyleboxOverride("focus", _styleTabFocusEmpty);
			}

			btn.AddThemeColorOverride("font_color", color);
			btn.AddThemeColorOverride("font_hover_color", ColorActiveText);
			btn.AddThemeColorOverride("font_pressed_color", ColorActiveText);
			btn.AddThemeColorOverride("font_focus_color", color);
			btn.AddThemeColorOverride("font_outline_color", outlineColor);
			btn.AddThemeConstantOverride("outline_size", isActive ? 4 : 3);
			btn.AddThemeFontSizeOverride("font_size", 28);
		}

		bool isMarket = tab == ShopTab.Market;
		if (_marketToolbar != null)
		{
			_marketToolbar.Visible = isMarket;
		}
		if (_cardsScroll != null)
		{
			_cardsScroll.OffsetTop = isMarket ? 42f : 0f;
			_cardsScroll.ScrollVertical = 0;
		}
		if (_postTradeBtn != null)
		{
			_postTradeBtn.Visible = isMarket;
		}

		if (tab == ShopTab.Market && _data != null && _data.IsOnlineSession && ApiClient.Instance != null)
		{
			_ = LoadServerMarketListingsAsync();
		}

		RebuildGrid(animate);
	}

	private List<ShopEntry> BuildCatalogForTab(ShopTab tab)
	{
		var list = new List<ShopEntry>();
		switch (tab)
		{
			case ShopTab.Characters:
				var characters = _data?.Characters ?? PlayerDataManager.CreateDefaultCharacters();
				foreach (var ch in characters)
				{
					string charDesc = ch.Role.Contains("Cướp bóc", StringComparison.OrdinalIgnoreCase)
						? "Vai trò Cướp bóc (tối đa 1 trên sân): móc bụi cỏ trốn đi rón rén mép cỏ né Quân Thủ Chợ, móc Tiền Lẻ & rút đạn Rổ Hàng rồi ôm bát chạy về nộp ví."
						: ch.Role.Contains("Khống chế", StringComparison.OrdinalIgnoreCase)
							? "Vai trò Khống chế tầm trung: ném que kem lạnh làm chậm kẻ địch và tích đủ 4 tầng để Đóng Băng cứng tuyến đầu, mở đường cho đồng đội dồn sát thương."
							: ch.Role.Contains("Sát thủ", StringComparison.OrdinalIgnoreCase)
								? "Vai trò Sát thủ cận chiến: tốc chạy khởi đầu ngang đội hình; mỗi khi hạ gục 1 địch sẽ kích hoạt 'Vào số 3!' (+40% tốc chạy & +35% tốc đánh trong 2s) để càn quét liên hoàn."
								: ch.Role.Contains("Đỡ đòn", StringComparison.OrdinalIgnoreCase)
									? "Vai trò Đỡ đòn tuyến đầu: máu & giáp dày; khi dưới 50% máu tự kích hoạt 'Chắn mâm!' (-30% sát thương trong 3.5s) và mỗi đòn đánh thứ 3 vả cá đẩy lùi địch."
									: $"Vai trò {ch.Role}. Mở khóa để chọn ra trận và nâng cấp chỉ số tại mục Nhân vật.";
					list.Add(new ShopEntry
					{
						Id = $"char_{ch.Id}",
						Tab = ShopTab.Characters,
						Kind = ShopEntryKind.Character,
						Name = ch.Name,
						Tag = ch.Role,
						Summary = $"ST {ch.Damage} · Máu {ch.Health} · Thủ {ch.Defense}%",
						Description = charDesc,
						Price = ch.Price,
						Currency = ch.Currency,
						AltPrice = ch.AltPrice,
						AltCurrency = ch.AltCurrency,
						IconPath = CharacterVisualCatalog.GetPortraitPath(ch.Id),
						IconTint = CharacterVisualCatalog.GetEffectiveTint(ch),
						CharacterId = ch.Id
					});
				}
				break;

			case ShopTab.Items:
				foreach (var item in GameCatalog.Consumables)
				{
					list.Add(new ShopEntry
					{
						Id = item.Id,
						Tab = ShopTab.Items,
						Kind = ShopEntryKind.ConsumableItem,
						Name = item.Name,
						Tag = item.Tag,
						Summary = item.Summary,
						Description = item.Description,
						Price = item.Price,
						Currency = item.Currency,
						IconPath = item.IconPath,
						IconTint = item.IconTint
					});
				}
				break;

			case ShopTab.Skins:
				foreach (var skin in GameCatalog.Skins)
				{
					list.Add(new ShopEntry
					{
						Id = skin.Id,
						Tab = ShopTab.Skins,
						Kind = ShopEntryKind.Skin,
						Name = skin.Name,
						Tag = skin.Tag,
						Summary = skin.Summary,
						Description = skin.Description,
						Price = skin.Price,
						Currency = skin.Currency,
						IconPath = skin.IconPath,
						IconTint = skin.IconTint
					});
				}
				break;

			case ShopTab.Market:
				if (_data != null && _data.IsOnlineSession)
				{
					foreach (var serverListing in _serverMarketListings)
					{
						if (serverListing.IsPlayerOwned)
						{
							list.Add(WrapMarketEntry(serverListing));
						}
					}
					foreach (var serverListing in _serverMarketListings)
					{
						if (!serverListing.IsPlayerOwned)
						{
							list.Add(WrapMarketEntry(serverListing));
						}
					}
				}
				else
				{
					if (_data != null)
					{
						foreach (var ownedListing in _data.PlayerMarketListings)
						{
							list.Add(WrapMarketEntry(ownedListing));
						}
					}
					foreach (var communityListing in CreateCommunityListings())
					{
						list.Add(WrapMarketEntry(communityListing));
					}
				}
				break;
		}
		return list;
	}

	private ShopEntry WrapMarketEntry(MarketTradeListing listing)
	{
		string giveText = FormatTradeAsset(listing.GiveType, listing.GiveItemId, listing.GiveAmount);
		string receiveText = FormatTradeAsset(listing.ReceiveType, listing.ReceiveItemId, listing.ReceiveAmount);
		string iconPath = GetTradeAssetIconPath(listing.ReceiveType, listing.ReceiveItemId);
		Color tint = GetTradeAssetTint(listing.ReceiveType, listing.ReceiveItemId);

		return new ShopEntry
		{
			Id = listing.Id,
			Tab = ShopTab.Market,
			Kind = ShopEntryKind.MarketTrade,
			Name = listing.SellerName,
			Tag = listing.IsPlayerOwned ? "Của bạn" : "Trao đổi",
			Summary = $"Đưa {giveText} · Nhận {receiveText}",
			Description = listing.IsPlayerOwned
				? $"Sạp bạn đang treo đổi {giveText} lấy {receiveText}. Bấm Thu hồi để lấy lại vật phẩm."
				: $"Bạn đưa {giveText} để đổi lấy {receiveText} từ {listing.SellerName}.",
			IconPath = iconPath,
			IconTint = tint,
			MarketListing = listing
		};
	}

	private static MarketTradeListing[] CreateCommunityListings() => new[]
	{
		new MarketTradeListing
		{
			Id = "npc_co_tu", SellerName = "Sạp Cô Tư", IsPlayerOwned = false,
			GiveType = TradeAssetType.Item, GiveItemId = "item_tra_da", GiveAmount = 2,
			ReceiveType = TradeAssetType.Item, ReceiveItemId = "item_gio_hang", ReceiveAmount = 1
		},
		new MarketTradeListing
		{
			Id = "npc_anh_hai", SellerName = "Sạp Anh Hai", IsPlayerOwned = false,
			GiveType = TradeAssetType.Item, GiveItemId = "item_bua_x2", GiveAmount = 1,
			ReceiveType = TradeAssetType.Item, ReceiveItemId = "item_nuoc_mia", ReceiveAmount = 2
		},
		new MarketTradeListing
		{
			Id = "npc_chu_sau", SellerName = "Sạp Chú Sáu", IsPlayerOwned = false,
			GiveType = TradeAssetType.Item, GiveItemId = "item_tra_da", GiveAmount = 3,
			ReceiveType = TradeAssetType.Rau, ReceiveAmount = 140
		},
		new MarketTradeListing
		{
			Id = "npc_be_na", SellerName = "Sạp Bé Na", IsPlayerOwned = false,
			GiveType = TradeAssetType.Item, GiveItemId = "item_hat_giong", GiveAmount = 2,
			ReceiveType = TradeAssetType.Item, ReceiveItemId = "item_giap_noi", ReceiveAmount = 1
		},
		new MarketTradeListing
		{
			Id = "npc_lao_bay", SellerName = "Sạp Lão Bảy", IsPlayerOwned = false,
			GiveType = TradeAssetType.Item, GiveItemId = "item_gio_hang", GiveAmount = 1,
			ReceiveType = TradeAssetType.Gold, ReceiveAmount = 420
		}
	};

	private void ConfigureGridForTab(ShopTab tab)
	{
		if (_cardsGrid == null) return;

		_cardsGrid.Columns = 4;
		_cardsGrid.AddThemeConstantOverride("h_separation", 24);
		_cardsGrid.AddThemeConstantOverride("v_separation", 26);
	}

	private void RebuildGrid(bool animate)
	{
		if (_cardsGrid == null) return;

		ConfigureGridForTab(_currentTab);
		ClearChildrenImmediate(_cardsGrid);

		var entries = BuildCatalogForTab(_currentTab);

		if (_currentTab == ShopTab.Skins && GameCatalog.IsSkinsFeatureLocked)
		{
			_cardsGrid.Columns = 1;
			var lockedCenter = new CenterContainer
			{
				CustomMinimumSize = new Vector2(1180, 560),
				SizeFlagsHorizontal = SizeFlags.ExpandFill,
				SizeFlagsVertical = SizeFlags.ExpandFill,
				MouseFilter = MouseFilterEnum.Ignore
			};
			var lockedCard = new PanelContainer
			{
				CustomMinimumSize = new Vector2(740, 340),
				MouseFilter = MouseFilterEnum.Ignore
			};
			lockedCard.AddThemeStyleboxOverride("panel", new StyleBoxFlat
			{
				BgColor = new Color(0.02f, 0.11f, 0.16f, 0.72f),
				BorderColor = new Color(0.95f, 0.78f, 0.34f, 0.62f),
				BorderWidthLeft = 2,
				BorderWidthTop = 2,
				BorderWidthRight = 2,
				BorderWidthBottom = 2,
				CornerRadiusTopLeft = 22,
				CornerRadiusTopRight = 22,
				CornerRadiusBottomRight = 22,
				CornerRadiusBottomLeft = 22,
				ContentMarginLeft = 42,
				ContentMarginTop = 36,
				ContentMarginRight = 42,
				ContentMarginBottom = 36
			});
			var vbox = new VBoxContainer
			{
				Alignment = BoxContainer.AlignmentMode.Center,
				MouseFilter = MouseFilterEnum.Ignore
			};
			vbox.AddThemeConstantOverride("separation", 18);

			var lockTex = GD.Load<Texture2D>("res://assets/sprites/ui/character_ui/icons/icon_slot_lock.png");
			if (lockTex != null)
			{
				vbox.AddChild(new TextureRect
				{
					Texture = lockTex,
					CustomMinimumSize = new Vector2(96, 122),
					SizeFlagsHorizontal = SizeFlags.ShrinkCenter,
					ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
					StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
					MouseFilter = MouseFilterEnum.Ignore
				});
			}

			var displayFont = MobileUiHelper.DisplayFont;
			var bodyFont = MobileUiHelper.BodyFont;
			var titleLbl = new Label
			{
				Text = "Trang phục đang khóa",
				HorizontalAlignment = HorizontalAlignment.Center
			};
			if (displayFont != null) titleLbl.AddThemeFontOverride("font", displayFont);
			titleLbl.AddThemeFontSizeOverride("font_size", 40);
			titleLbl.AddThemeColorOverride("font_color", new Color(1f, 0.94f, 0.76f, 1f));
			titleLbl.AddThemeColorOverride("font_outline_color", new Color(0.03f, 0.12f, 0.16f, 0.96f));
			titleLbl.AddThemeConstantOverride("outline_size", 5);
			vbox.AddChild(titleLbl);

			var descLbl = new Label
			{
				Text = "Trang phục riêng cho từng nhân vật đang được thiết kế · Sắp ra mắt!",
				HorizontalAlignment = HorizontalAlignment.Center,
				AutowrapMode = TextServer.AutowrapMode.WordSmart
			};
			if (bodyFont != null) descLbl.AddThemeFontOverride("font", bodyFont);
			descLbl.AddThemeFontSizeOverride("font_size", 27);
			descLbl.AddThemeColorOverride("font_color", new Color(0.90f, 0.97f, 0.95f, 0.94f));
			vbox.AddChild(descLbl);

			lockedCard.AddChild(vbox);
			lockedCenter.AddChild(lockedCard);
			_cardsGrid.AddChild(lockedCenter);
		}
		else if (entries.Count == 0 && _currentTab == ShopTab.Market && _data != null && _data.IsOnlineSession)
		{
			_cardsGrid.Columns = 1;
			if (_isLoadingServerMarket)
			{
				var shimmer = MobileUiHelper.CreateShimmerSkeletonList(4, new Vector2(290, 320), columns: 4, separation: 24);
				_cardsGrid.AddChild(shimmer);
			}
			else
			{
				var emptyLabel = new Label
				{
					Text = "Chưa có sạp hàng nào đang mở — bấm 'Đăng trao đổi' phía trên để mở sạp đầu tiên!",
					HorizontalAlignment = HorizontalAlignment.Center,
					AutowrapMode = TextServer.AutowrapMode.WordSmart,
					CustomMinimumSize = new Vector2(820, 120),
					SizeFlagsHorizontal = SizeFlags.ExpandFill
				};
				emptyLabel.AddThemeFontSizeOverride("font_size", 28);
				emptyLabel.AddThemeColorOverride("font_color", new Color(0.95f, 0.90f, 0.78f, 0.92f));
				_cardsGrid.AddChild(emptyLabel);
			}
		}
		else
		{
			for (int i = 0; i < entries.Count; i++)
			{
				var entry = entries[i];
				Control card = entry.Kind switch
				{
					ShopEntryKind.Character => CreateCharacterHeroCard(entry),
					ShopEntryKind.Skin => CreateSkinPortraitCard(entry),
					ShopEntryKind.MarketTrade => CreateMarketTradeCard(entry),
					_ => CreateCompactTileCard(entry)
				};
				_cardsGrid.AddChild(card);
			}

			// Khi tổng thẻ ít hơn 4, thêm ô giữ chỗ trong suốt để thẻ không bị kéo giãn bề ngang
			if (entries.Count > 0 && entries.Count < 4)
			{
				for (int pad = entries.Count; pad < 4; pad++)
				{
					var spacer = new Control
					{
						CustomMinimumSize = new Vector2(296, 1),
						SizeFlagsHorizontal = SizeFlags.ExpandFill,
						MouseFilter = MouseFilterEnum.Ignore
					};
					_cardsGrid.AddChild(spacer);
				}
			}
		}

		if (animate)
		{
			_cardsGrid.Modulate = new Color(1, 1, 1, 0);
			var tween = CreateTween();
			tween.TweenProperty(_cardsGrid, "modulate:a", 1.0f, 0.16f)
				.SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.Out);
		}
		else
		{
			_cardsGrid.Modulate = Colors.White;
		}
	}

	/// <summary>
	/// Card tướng dọc (4 cột × 1 hàng) tạo từ prefab shop_character_card.tscn:
	/// - Bấm vào ảnh/thẻ → chuyển sang trang Nhân vật để xem preview kèm thông số ở InfoPanel.
	/// - Bấm vào nút Vàng hoặc Rau bên dưới ruy-băng tên → mở modal mua.
	/// </summary>
	private Control CreateCharacterHeroCard(ShopEntry entry)
	{
		GetOwnershipState(entry, out bool isOwned, out _, out _);

		var card = _characterCardScene.Instantiate<PanelContainer>();

		if (card.FindChild("CardBg", true, false) is TextureRect cardBg)
		{
			var targetTex = isOwned ? _cardUnlockedTex : _cardLockedTex;
			if (targetTex != null) cardBg.Texture = targetTex;
		}

		if (card.FindChild("HeroImage", true, false) is TextureRect heroImage)
		{
			heroImage.Texture = LoadIcon(entry.IconPath);
			heroImage.Modulate = isOwned ? entry.IconTint : entry.IconTint * new Color(0.82f, 0.84f, 0.88f, 0.95f);
		}

		if (card.FindChild("LockIcon", true, false) is Control lockControl)
		{
			lockControl.Visible = !isOwned && _lockIconTexture != null;
			if (_lockIconTexture != null)
			{
				if (lockControl is TextureRect lockTexRect)
				{
					lockTexRect.Texture = _lockIconTexture;
				}
				else
				{
					if (lockControl.GetNodeOrNull<TextureRect>("Face") is TextureRect face) face.Texture = _lockIconTexture;
					if (lockControl.GetNodeOrNull<TextureRect>("Shadow") is TextureRect shadow) shadow.Texture = _lockIconTexture;
				}
			}
		}

		if (card.FindChild("NameRibbon", true, false) is PanelContainer nameRibbon)
		{
			var ribbonStyle = isOwned ? _ribbonUnlockedStyle : _ribbonLockedStyle;
			if (ribbonStyle != null) nameRibbon.AddThemeStyleboxOverride("panel", ribbonStyle);
		}

		if (card.FindChild("NameLabel", true, false) is Label nameLabel)
		{
			nameLabel.Text = entry.Name;
			int len = entry.Name?.Length ?? 0;
			int fitSize = len >= 15 ? 27 : (len >= 13 ? 30 : 34);
			nameLabel.AddThemeFontSizeOverride("font_size", fitSize);
		}

		if (card.FindChild("ActionsRow", true, false) is Control actionsRow)
		{
			ClearChildrenImmediate(actionsRow);
			if (isOwned)
			{
				actionsRow.AddChild(CreateOwnedFramelessBadge());
			}
			else
			{
				bool hasDual = entry.AltPrice > 0;
				float pillWidth = hasDual ? 142f : 228f;
				int fontSize = hasDual ? 25 : 28;
				int iconSize = hasDual ? 27 : 31;

				actionsRow.AddChild(InstantiateActionButton(
					$"{entry.Price:N0}",
					GetShopPillCurrencyIcon(entry.Currency),
					entry.Currency == CurrencyType.Rau ? ActionPillVariant.Cabbage : ActionPillVariant.Gold,
					disabled: false,
					onPressed: () => OpenCharacterUnlockModal(entry, entry.Currency, entry.Price),
					minWidth: pillWidth,
					fontSize: fontSize,
					iconSize: iconSize,
					height: 66f));

				if (hasDual)
				{
					actionsRow.AddChild(InstantiateActionButton(
						$"{entry.AltPrice:N0}",
						GetShopPillCurrencyIcon(entry.AltCurrency),
						entry.AltCurrency == CurrencyType.Rau ? ActionPillVariant.Cabbage : ActionPillVariant.Gold,
						disabled: false,
						onPressed: () => OpenCharacterUnlockModal(entry, entry.AltCurrency, entry.AltPrice),
						minWidth: pillWidth,
						fontSize: fontSize,
						iconSize: iconSize,
						height: 66f));
				}
			}
		}

		// Bấm vào card (ngoài nút mua) → mở preview bên character_screen.tscn (phân biệt chạm vs vuốt lướt dọc)
		AttachScrollSafeTap(card, () => NavigateToCharacterPreview(entry.CharacterId));

		return card;
	}

	/// <summary>
	/// Card vuông (4 cột × 2 hàng) cho tab Trang phục tạo từ prefab shop_skin_card.tscn.
	/// </summary>
	private Control CreateSkinPortraitCard(ShopEntry entry)
	{
		GetOwnershipState(entry, out bool isOwned, out bool isEquipped, out _);

		var card = _skinCardScene.Instantiate<PanelContainer>();

		if (card.FindChild("IconFrame", true, false) is PanelContainer iconFrame)
		{
			var frameStyle = isOwned ? _iconFrameGreenStyle : _iconFramePurpleStyle;
			if (frameStyle != null) iconFrame.AddThemeStyleboxOverride("panel", frameStyle);
		}

		if (card.FindChild("SkinImage", true, false) is TextureRect skinImage)
		{
			skinImage.Texture = LoadIcon(entry.IconPath);
			skinImage.Modulate = isOwned ? entry.IconTint : entry.IconTint * new Color(0.80f, 0.80f, 0.86f, 0.94f);
		}

		if (card.FindChild("TagLabel", true, false) is Label tagLabel)
		{
			tagLabel.Text = entry.Tag;
		}

		if (card.FindChild("LockIcon", true, false) is Control lockControl)
		{
			lockControl.Visible = !isOwned && _lockIconTexture != null;
			if (_lockIconTexture != null)
			{
				if (lockControl is TextureRect lockTexRect)
				{
					lockTexRect.Texture = _lockIconTexture;
				}
				else
				{
					if (lockControl.GetNodeOrNull<TextureRect>("Face") is TextureRect face) face.Texture = _lockIconTexture;
					if (lockControl.GetNodeOrNull<TextureRect>("Shadow") is TextureRect shadow) shadow.Texture = _lockIconTexture;
				}
			}
		}

		if (card.FindChild("NameLabel", true, false) is Label nameLabel)
		{
			nameLabel.Text = entry.Name;
		}

		if (card.FindChild("SummaryLabel", true, false) is Label summaryLabel)
		{
			summaryLabel.Text = entry.Summary;
		}

		bool btnDisabled = false;
		if (card.FindChild("ActionsRow", true, false) is Control actionsRow)
		{
			ClearChildrenImmediate(actionsRow);
			actionsRow.AddChild(BuildEntryActionPill(entry, isOwned, isEquipped, out btnDisabled));
		}

		AttachCardClick(card, entry, btnDisabled);
		return card;
	}

	/// <summary>
	/// Card vuông (4 cột × 2 hàng) cho tab Vật phẩm tạo từ prefab shop_compact_card.tscn.
	/// </summary>
	private Control CreateCompactTileCard(ShopEntry entry)
	{
		GetOwnershipState(entry, out bool isOwned, out bool isEquipped, out int itemQty);

		var card = _compactCardScene.Instantiate<PanelContainer>();

		if (card.FindChild("TagLabel", true, false) is Label tagLabel)
		{
			tagLabel.Text = entry.Tag;
		}

		var statusBadge = card.FindChild("StatusBadge", true, false) as PanelContainer;
		var statusLabel = card.FindChild("StatusLabel", true, false) as Label;
		if (statusBadge != null && statusLabel != null)
		{
			if (itemQty > 0)
			{
				statusBadge.Visible = true;
				statusBadge.AddThemeStyleboxOverride("panel", _styleBadgeQty);
				statusLabel.Text = $"x{itemQty}";
				statusLabel.AddThemeColorOverride("font_color", new Color(1f, 0.94f, 0.72f, 1f));
			}
			else if (!string.IsNullOrEmpty(entry.BadgeText))
			{
				statusBadge.Visible = true;
				statusBadge.AddThemeStyleboxOverride("panel", _styleBadgeOwned);
				statusLabel.Text = entry.BadgeText;
				statusLabel.AddThemeColorOverride("font_color", new Color(0.84f, 1f, 0.88f, 1f));
			}
			else
			{
				statusBadge.Visible = false;
			}
		}

		if (card.FindChild("IconFrame", true, false) is PanelContainer iconFrame)
		{
			var frameStyle = GetItemIconFrameStyle(entry);
			if (frameStyle != null) iconFrame.AddThemeStyleboxOverride("panel", frameStyle);
		}

		if (card.FindChild("ItemImage", true, false) is TextureRect itemImage)
		{
			itemImage.Texture = LoadIcon(entry.IconPath);
			itemImage.Modulate = entry.IconTint;
		}

		if (card.FindChild("NameLabel", true, false) is Label nameLabel)
		{
			nameLabel.Text = entry.Name;
		}

		if (card.FindChild("SummaryLabel", true, false) is Label summaryLabel)
		{
			summaryLabel.Text = entry.Summary;
		}

		bool btnDisabled = false;
		if (card.FindChild("ActionsRow", true, false) is Control actionsRow)
		{
			ClearChildrenImmediate(actionsRow);
			actionsRow.AddChild(BuildEntryActionPill(entry, isOwned, isEquipped, out btnDisabled));
		}

		string holdDetail = string.IsNullOrWhiteSpace(entry.Description)
			? entry.Summary
			: $"{entry.Summary}\n{entry.Description}";
		MobileUiHelper.AttachHoldTooltip(card, entry.Name, holdDetail);
		AttachCardClick(card, entry, btnDisabled);
		return card;
	}

	private StyleBoxTexture GetItemIconFrameStyle(ShopEntry entry)
	{
		if (entry == null) return _iconFrameBronzeStyle;

		if (entry.Id.Contains("ve_ruong", StringComparison.OrdinalIgnoreCase) ||
			entry.Id.Contains("ticket", StringComparison.OrdinalIgnoreCase) ||
			entry.Name.Contains("Vé", StringComparison.OrdinalIgnoreCase) ||
			entry.Name.Contains("Rương", StringComparison.OrdinalIgnoreCase))
		{
			return _iconFramePurpleStyle;
		}

		if (entry.Name.Contains("Rau", StringComparison.OrdinalIgnoreCase) ||
			entry.Name.Contains("Hạt", StringComparison.OrdinalIgnoreCase) ||
			entry.Name.Contains("Mía", StringComparison.OrdinalIgnoreCase) ||
			entry.Id.Contains("hat_giong", StringComparison.OrdinalIgnoreCase) ||
			entry.Id.Contains("rau", StringComparison.OrdinalIgnoreCase))
		{
			return _iconFrameGreenStyle;
		}

		return _iconFrameBronzeStyle;
	}

	/// <summary>
	/// Card trao đổi người chơi trong tab Chợ phiên tạo từ prefab shop_market_card.tscn.
	/// </summary>
	private Control CreateMarketTradeCard(ShopEntry entry)
	{
		var listing = entry.MarketListing;
		bool isMine = listing.IsPlayerOwned;

		var card = _marketCardScene.Instantiate<PanelContainer>();

		if (card.FindChild("SellerBadge", true, false) is PanelContainer sellerBadge && isMine)
		{
			sellerBadge.AddThemeStyleboxOverride("panel", _styleBadgeQty);
		}
		if (card.FindChild("SellerLabel", true, false) is Label sellerLabel)
		{
			sellerLabel.Text = listing.SellerName;
		}

		if (card.FindChild("StatusBadge", true, false) is PanelContainer statusBadge && isMine)
		{
			statusBadge.AddThemeStyleboxOverride("panel", _styleBadgeOwned);
		}
		if (card.FindChild("StatusLabel", true, false) is Label statusLabel)
		{
			statusLabel.Text = isMine ? "Đang treo" : "Trao đổi";
		}

		if (card.FindChild("GiveRoleLabel", true, false) is Label giveRoleLabel)
		{
			giveRoleLabel.Text = isMine ? "Đang gửi" : "Bạn đưa";
		}
		if (card.FindChild("GiveIcon", true, false) is TextureRect giveIcon)
		{
			giveIcon.Texture = LoadIcon(GetTradeAssetIconPath(listing.GiveType, listing.GiveItemId));
			giveIcon.Modulate = GetTradeAssetTint(listing.GiveType, listing.GiveItemId);
		}
		if (card.FindChild("GiveAmountLabel", true, false) is Label giveAmountLabel)
		{
			giveAmountLabel.Text = FormatTradeAsset(listing.GiveType, listing.GiveItemId, listing.GiveAmount);
		}
		if (card.FindChild("GiveStockLabel", true, false) is Label giveStockLabel)
		{
			giveStockLabel.Visible = !isMine;
			if (!isMine)
			{
				int owned = GetTradeAssetOwned(listing.GiveType, listing.GiveItemId);
				giveStockLabel.Text = $"Có: {owned:N0}";
				giveStockLabel.AddThemeColorOverride("font_color", owned >= listing.GiveAmount ? ColorRauText : ColorErrorText);
			}
		}

		if (card.FindChild("ReceiveRoleLabel", true, false) is Label receiveRoleLabel)
		{
			receiveRoleLabel.Text = isMine ? "Sẽ nhận" : "Bạn nhận";
		}
		if (card.FindChild("ReceiveIcon", true, false) is TextureRect receiveIcon)
		{
			receiveIcon.Texture = LoadIcon(GetTradeAssetIconPath(listing.ReceiveType, listing.ReceiveItemId));
			receiveIcon.Modulate = GetTradeAssetTint(listing.ReceiveType, listing.ReceiveItemId);
		}
		if (card.FindChild("ReceiveAmountLabel", true, false) is Label receiveAmountLabel)
		{
			receiveAmountLabel.Text = FormatTradeAsset(listing.ReceiveType, listing.ReceiveItemId, listing.ReceiveAmount);
		}

		if (card.FindChild("ActionsRow", true, false) is Control actionsRow)
		{
			ClearChildrenImmediate(actionsRow);
			actionsRow.AddChild(InstantiateActionButton(
				isMine ? "Thu hồi" : "Trao đổi",
				null,
				isMine ? ActionPillVariant.CancelRed : ActionPillVariant.Gold,
				disabled: false,
				onPressed: () => OnEntryClicked(entry),
				minWidth: 214f,
				height: 64f));
		}

		MobileUiHelper.AttachHoldTooltip(card, entry.Name, entry.Description);
		AttachCardClick(card, entry, false);
		return card;
	}

	private static void ClearChildrenImmediate(Node container)
	{
		for (int i = container.GetChildCount() - 1; i >= 0; i--)
		{
			var child = container.GetChild(i);
			container.RemoveChild(child);
			child.QueueFree();
		}
	}

	private Texture2D GetShopPillCurrencyIcon(CurrencyType currency) =>
		currency == CurrencyType.Rau ? _shopCabbageIconTex : _shopCoinIconTex;

	private Control BuildEntryActionPill(ShopEntry entry, bool isOwned, bool isEquipped, out bool disabled)
	{
		disabled = false;

		if (entry.Kind == ShopEntryKind.Skin && isOwned)
		{
			disabled = isEquipped;
			if (isEquipped) return CreateOwnedFramelessBadge();
			return InstantiateActionButton(
				"Trang bị",
				null,
				ActionPillVariant.Cabbage,
				disabled: false,
				onPressed: () => OnEntryClicked(entry),
				minWidth: 216f,
				height: 64f);
		}

		if (entry.Price == 0)
		{
			return InstantiateActionButton(
				"Miễn phí",
				null,
				ActionPillVariant.Cabbage,
				disabled: false,
				onPressed: () => OnEntryClicked(entry),
				minWidth: 216f,
				height: 64f);
		}

		return InstantiateActionButton(
			$"{entry.Price:N0}",
			GetShopPillCurrencyIcon(entry.Currency),
			entry.Currency == CurrencyType.Rau ? ActionPillVariant.Cabbage : ActionPillVariant.Gold,
			disabled: false,
			onPressed: () => OnEntryClicked(entry),
			minWidth: 216f,
			height: 64f);
	}

	private Control CreateOwnedFramelessBadge()
	{
		var row = new HBoxContainer
		{
			CustomMinimumSize = new Vector2(0f, 66f),
			Alignment = BoxContainer.AlignmentMode.Center,
			MouseFilter = MouseFilterEnum.Ignore
		};
		row.AddThemeConstantOverride("separation", 8);

		if (_shopCheckIconTex != null)
		{
			row.AddChild(new TextureRect
			{
				Texture = _shopCheckIconTex,
				CustomMinimumSize = new Vector2(28f, 28f),
				SizeFlagsVertical = SizeFlags.ShrinkCenter,
				ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
				StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
				MouseFilter = MouseFilterEnum.Ignore
			});
		}

		var lbl = new Label
		{
			Text = "Đã sở hữu",
			HorizontalAlignment = HorizontalAlignment.Center,
			VerticalAlignment = VerticalAlignment.Center,
			SizeFlagsVertical = SizeFlags.ShrinkCenter,
			MouseFilter = MouseFilterEnum.Ignore
		};
		if (MobileUiHelper.DisplayFont != null) lbl.AddThemeFontOverride("font", MobileUiHelper.DisplayFont);
		lbl.AddThemeFontSizeOverride("font_size", 28);
		lbl.AddThemeColorOverride("font_color", new Color(0.92f, 1.0f, 0.90f, 1f));
		lbl.AddThemeColorOverride("font_outline_color", new Color(0.02f, 0.15f, 0.17f, 0.98f));
		lbl.AddThemeConstantOverride("outline_size", 5);
		lbl.AddThemeColorOverride("font_shadow_color", new Color(0f, 0f, 0f, 0.55f));
		lbl.AddThemeConstantOverride("shadow_offset_y", 2);
		row.AddChild(lbl);

		return row;
	}

	private Control InstantiateActionButton(
		string text,
		Texture2D currencyIcon,
		ActionPillVariant variant,
		bool disabled,
		Action onPressed,
		float minWidth = 216f,
		int fontSize = 27,
		int iconSize = 30,
		float height = 66f)
	{
		var pill = _priceButtonScene.Instantiate<PanelContainer>();
		pill.CustomMinimumSize = new Vector2(minWidth, height);
		pill.MouseDefaultCursorShape = disabled ? CursorShape.Arrow : CursorShape.PointingHand;

		StyleBox targetStyle = variant switch
		{
			ActionPillVariant.Cabbage => _pillCabbageStyle,
			ActionPillVariant.Owned => _pillOwnedStyle,
			ActionPillVariant.CancelRed => _pillCancelRedStyle,
			_ => _pillGoldStyle
		};
		if (targetStyle != null)
		{
			pill.AddThemeStyleboxOverride("panel", targetStyle);
		}

		Color outlineColor = variant switch
		{
			ActionPillVariant.Cabbage => new Color(0.24f, 0.10f, 0.02f, 0.98f),
			ActionPillVariant.Owned => new Color(0.02f, 0.12f, 0.16f, 0.98f),
			ActionPillVariant.CancelRed => new Color(0.28f, 0.02f, 0.02f, 0.98f),
			_ => new Color(0.02f, 0.14f, 0.20f, 0.98f)
		};

		Color labelColor = variant switch
		{
			ActionPillVariant.Gold => new Color(1f, 0.97f, 0.84f, 1f),
			_ => new Color(1f, 0.99f, 0.96f, 1f)
		};

		if (pill.FindChild("IconBadge", true, false) is PanelContainer iconBadge)
		{
			iconBadge.Visible = currencyIcon != null;
			var badgeStyle = variant switch
			{
				ActionPillVariant.Cabbage => _iconBadgeRauStyle,
				ActionPillVariant.Owned => _iconBadgeOwnedStyle,
				_ => _iconBadgeGoldStyle
			};
			if (badgeStyle != null) iconBadge.AddThemeStyleboxOverride("panel", badgeStyle);
		}

		if (pill.FindChild("CurrencyIcon", true, false) is TextureRect iconRect)
		{
			iconRect.Visible = currencyIcon != null;
			int innerIcon = Mathf.Max(26, iconSize + 2);
			iconRect.CustomMinimumSize = new Vector2(innerIcon, innerIcon);
			if (currencyIcon != null) iconRect.Texture = currencyIcon;
		}

		if (pill.FindChild("PriceLabel", true, false) is Label priceLabel)
		{
			priceLabel.Text = text;
			priceLabel.AddThemeFontSizeOverride("font_size", fontSize);
			priceLabel.AddThemeColorOverride("font_color", labelColor);
			priceLabel.AddThemeColorOverride("font_outline_color", outlineColor);
			priceLabel.AddThemeConstantOverride("outline_size", 5);
			priceLabel.AddThemeColorOverride("font_shadow_color", new Color(0f, 0f, 0f, 0.62f));
			priceLabel.AddThemeConstantOverride("shadow_offset_y", 2);
		}

		if (pill.FindChild("HitBtn", true, false) is Button hitBtn)
		{
			hitBtn.Disabled = disabled;
			hitBtn.MouseDefaultCursorShape = disabled ? CursorShape.Arrow : CursorShape.PointingHand;
			if (onPressed != null && !disabled)
			{
				hitBtn.Pressed += () =>
				{
					if (MobileUiHelper.WasScrollDraggedRecently || MobileUiHelper.WasHoldTooltipTriggeredRecently()) return;
					onPressed();
				};
				UIButtonHelper.AttachBounceEffect(hitBtn, targetControl: pill);
			}
		}

		return pill;
	}

	private void AttachCardClick(Control card, ShopEntry entry, bool disabled)
	{
		if (disabled)
		{
			card.MouseFilter = MouseFilterEnum.Pass;
			return;
		}
		AttachScrollSafeTap(card, () => OnEntryClicked(entry));
	}

	private void AttachScrollSafeTap(Control card, Action onTap)
	{
		card.MouseFilter = MouseFilterEnum.Pass;
		bool tracking = false;
		Vector2 downPos = Vector2.Zero;
		int downScrollY = 0;

		card.GuiInput += (InputEvent @event) =>
		{
			if (@event is InputEventMouseButton mb && mb.ButtonIndex == MouseButton.Left)
			{
				if (mb.Pressed)
				{
					tracking = true;
					downPos = mb.GlobalPosition;
					downScrollY = _cardsScroll?.ScrollVertical ?? 0;
				}
				else if (tracking)
				{
					tracking = false;
					if (MobileUiHelper.WasHoldTooltipTriggeredRecently()) return;
					int curScrollY = _cardsScroll?.ScrollVertical ?? 0;
					if (mb.GlobalPosition.DistanceTo(downPos) < 18f && Math.Abs(curScrollY - downScrollY) < 12)
					{
						onTap?.Invoke();
					}
				}
			}
			else if (@event is InputEventScreenTouch st)
			{
				if (st.Pressed)
				{
					tracking = true;
					downPos = st.Position;
					downScrollY = _cardsScroll?.ScrollVertical ?? 0;
				}
				else if (tracking)
				{
					tracking = false;
					if (MobileUiHelper.WasHoldTooltipTriggeredRecently()) return;
					int curScrollY = _cardsScroll?.ScrollVertical ?? 0;
					if (st.Position.DistanceTo(downPos) < 22f && Math.Abs(curScrollY - downScrollY) < 14)
					{
						onTap?.Invoke();
					}
				}
			}
		};
	}

	private void GetOwnershipState(ShopEntry entry, out bool isOwned, out bool isEquipped, out int itemQty)
	{
		bool isCharUnlocked = entry.Kind == ShopEntryKind.Character && IsCharacterUnlocked(entry.CharacterId);
		bool isCharSelected = isCharUnlocked && _data != null && _data.SelectedCharacterIndex == entry.CharacterId;
		bool isSkinUnlocked = entry.Kind == ShopEntryKind.Skin && (_data?.IsSkinUnlocked(entry.Id) ?? entry.Id == "outfit_default");
		bool isSkinEquipped = isSkinUnlocked && (_data?.EquippedShopSkinId == entry.Id);
		itemQty = entry.Kind == ShopEntryKind.ConsumableItem ? (_data?.GetItemQuantity(entry.Id) ?? 0) : 0;

		isOwned = isCharUnlocked || isSkinUnlocked;
		isEquipped = isCharSelected || isSkinEquipped;
	}

	private void NavigateToCharacterPreview(int characterId)
	{
		if (characterId < 0) return;

		if (_data != null)
		{
			_data.PendingPreviewCharacterIndex = characterId;
		}

		if (_shellSidebar != null)
		{
			_shellSidebar.SelectTab(1);
			return;
		}

		var sidebar = GetNodeOrNull<LeftSidebar>("LeftSidebar");
		var tabChars = sidebar?.GetNodeOrNull<SidebarTab>("TabsVBox/Tab1_NhanVat");
		if (tabChars != null)
		{
			tabChars.EmitSignal(SidebarTab.SignalName.TabSelected, 1);
		}
		else
		{
			GetTree().ChangeSceneToFile("res://scenes/ui/character_screen.tscn");
		}
	}

	private void OpenCharacterUnlockModal(ShopEntry entry, CurrencyType currency, int price)
	{
		if (entry == null || IsCharacterUnlocked(entry.CharacterId)) return;

		_pendingUnlockCurrency = currency;
		_pendingUnlockPrice = price;
		OpenBuyModal(entry);
	}

	private void OnEntryClicked(ShopEntry entry)
	{
		if (entry == null) return;

		if (entry.Kind == ShopEntryKind.Character)
		{
			if (IsCharacterUnlocked(entry.CharacterId))
			{
				if (_data != null && _data.SetSelectedCharacter(entry.CharacterId))
				{
					ShowToast($"Đã chọn nhân vật {entry.Name} ra trận!");
					RebuildGrid(animate: false);
				}
			}
			else
			{
				OpenCharacterUnlockModal(entry, entry.Currency, entry.Price);
			}
			return;
		}

		if (entry.Kind == ShopEntryKind.Skin && GameCatalog.IsSkinsFeatureLocked)
		{
			ShowToast("Trang phục nhân vật đang được thiết kế · Sắp ra mắt!");
			return;
		}

		if (entry.Kind == ShopEntryKind.Skin && (_data?.IsSkinUnlocked(entry.Id) ?? false))
		{
			if (_data != null && _data.TryEquipShopSkin(entry.Id))
			{
				ShowToast($"Đã trang bị {entry.Name}!");
				RebuildGrid(animate: false);
			}
			return;
		}

		if (entry.Kind == ShopEntryKind.MarketTrade && entry.MarketListing != null && entry.MarketListing.IsPlayerOwned)
		{
			var ownedListing = entry.MarketListing;
			string giveSummary = FormatTradeAsset(ownedListing.GiveType, ownedListing.GiveItemId, ownedListing.GiveAmount);
			var refundIcon = LoadIcon(GetTradeAssetIconPath(ownedListing.GiveType, ownedListing.GiveItemId));
			MobileUiHelper.ShowConfirmDialog(
				this,
				"Thu hồi sạp hàng",
				$"Bạn muốn gỡ sạp và nhận lại {giveSummary} về túi đồ?",
				"Thu hồi",
				() =>
				{
					if (_data != null && _data.IsOnlineSession && ApiClient.Instance != null)
					{
						if (!_isMarketActionBusy)
						{
							_ = CancelServerMarketListingAsync(ownedListing.Id);
						}
						return;
					}
					if (_data != null && _data.TryCancelPlayerMarketListing(ownedListing.Id))
					{
						ShowToast("Đã thu hồi vật phẩm về túi đồ!");
						RebuildGrid(animate: false);
					}
				},
				cancelText: "Giữ lại",
				icon: refundIcon);
			return;
		}

		_pendingUnlockCurrency = entry.Currency;
		_pendingUnlockPrice = entry.Price;
		OpenBuyModal(entry);
	}

	private void OpenBuyModal(ShopEntry entry)
	{
		if (_buyModal == null || entry == null) return;
		if (entry.Kind == ShopEntryKind.Skin && GameCatalog.IsSkinsFeatureLocked) return;

		_pendingEntry = entry;
		_pendingQuantity = 1;

		if (_buyModalTitle != null)
		{
			_buyModalTitle.Text = entry.Kind switch
			{
				ShopEntryKind.Character => "Mở khóa nhân vật",
				ShopEntryKind.Skin => "Mở khóa trang phục",
				ShopEntryKind.MarketTrade => "Xác nhận trao đổi",
				_ => "Xác nhận mua vật phẩm"
			};
		}

		if (_buyPreviewTexture != null)
		{
			_buyPreviewTexture.Texture = LoadIcon(entry.IconPath);
			_buyPreviewTexture.Modulate = entry.IconTint;
		}

		bool isCharacter = entry.Kind == ShopEntryKind.Character;
		if (_buyItemName != null) _buyItemName.Text = entry.Name;
		if (_buyItemTag != null)
		{
			_buyItemTag.Visible = !isCharacter;
			if (!isCharacter)
			{
				_buyItemTag.Text = entry.Kind == ShopEntryKind.MarketTrade ? entry.Summary : $"{entry.Tag} · {entry.Summary}";
			}
		}
		if (_buyItemDesc != null)
		{
			_buyItemDesc.Visible = !isCharacter;
			if (!isCharacter)
			{
				_buyItemDesc.Text = entry.Description;
			}
		}

		if (_buyQuantityRow != null)
		{
			_buyQuantityRow.Visible = entry.Kind == ShopEntryKind.ConsumableItem;
		}

		if (_buyPriceTitle != null)
		{
			_buyPriceTitle.Text = entry.Kind == ShopEntryKind.MarketTrade
				? "Bạn đưa:"
				: "Tổng thanh toán:";
		}

		if (_buyConfirmBtn != null)
		{
			_buyConfirmBtn.Text = entry.Kind == ShopEntryKind.MarketTrade
				? "Trao Đổi"
				: "Mua Ngay";
		}

		RefreshBuyModalPricing();
		AnimateModalOpen(_buyModal, _buyDialogBox, ref _buyModalTween);
	}

	private void ChangePendingQuantity(int delta)
	{
		if (_pendingEntry == null || _pendingEntry.Kind != ShopEntryKind.ConsumableItem) return;

		_pendingQuantity = Mathf.Clamp(_pendingQuantity + delta, 1, 99);
		RefreshBuyModalPricing();
	}

	private void RefreshBuyModalPricing()
	{
		if (_pendingEntry == null) return;

		if (_pendingEntry.Kind == ShopEntryKind.MarketTrade && _pendingEntry.MarketListing != null)
		{
			var listing = _pendingEntry.MarketListing;
			int owned = GetTradeAssetOwned(listing.GiveType, listing.GiveItemId);
			bool enoughTrade = owned >= listing.GiveAmount;
			string giveName = FormatTradeAsset(listing.GiveType, listing.GiveItemId, listing.GiveAmount);

			if (_buyPriceCurrencyIcon != null)
			{
				_buyPriceCurrencyIcon.Texture = LoadIcon(GetTradeAssetIconPath(listing.GiveType, listing.GiveItemId));
				_buyPriceCurrencyIcon.Modulate = GetTradeAssetTint(listing.GiveType, listing.GiveItemId);
				_buyPriceCurrencyIcon.Visible = true;
			}
			if (_buyPriceLabel != null)
			{
				_buyPriceLabel.Text = giveName;
				_buyPriceLabel.AddThemeColorOverride("font_color", ColorModalGoldText);
			}
			if (_buyBalanceLabel != null)
			{
				_buyBalanceLabel.Text = enoughTrade
					? $"Trong túi hiện có: {owned:N0} (Đủ để trao đổi)"
					: $"Trong túi hiện có: {owned:N0} (Thiếu {listing.GiveAmount - owned:N0})";
				_buyBalanceLabel.AddThemeColorOverride("font_color", enoughTrade ? ColorModalRauText : ColorModalErrorText);
			}
			return;
		}

		CurrencyType activeCurrency = _pendingEntry.Kind == ShopEntryKind.Character ? _pendingUnlockCurrency : _pendingEntry.Currency;
		int unitPrice = _pendingEntry.Kind == ShopEntryKind.Character ? _pendingUnlockPrice : _pendingEntry.Price;
		int totalCost = unitPrice * _pendingQuantity;
		int currentBalance = GetBalance(activeCurrency);
		string unit = GetCurrencyName(activeCurrency);
		bool hasEnough = currentBalance >= totalCost;

		if (_buyQtyValueLabel != null) _buyQtyValueLabel.Text = _pendingQuantity.ToString();
		if (_buyQtyMinusBtn != null) _buyQtyMinusBtn.Disabled = _pendingQuantity <= 1;
		if (_buyQtyPlusBtn != null) _buyQtyPlusBtn.Disabled = _pendingQuantity >= 99;

		if (_buyPriceCurrencyIcon != null)
		{
			_buyPriceCurrencyIcon.Texture = GetCurrencyIcon(activeCurrency);
			_buyPriceCurrencyIcon.Modulate = Colors.White;
			_buyPriceCurrencyIcon.Visible = totalCost > 0;
		}

		if (_buyPriceLabel != null)
		{
			_buyPriceLabel.Text = totalCost == 0 ? "Miễn phí" : $"{totalCost:N0} {unit}";
			_buyPriceLabel.AddThemeColorOverride("font_color",
				activeCurrency == CurrencyType.Rau ? ColorModalRauText : ColorModalGoldText);
		}

		if (_buyBalanceLabel != null)
		{
			if (totalCost == 0)
			{
				_buyBalanceLabel.Text = "Quà hỗ trợ nhận miễn phí 1 lần";
				_buyBalanceLabel.AddThemeColorOverride("font_color", ColorModalRauText);
			}
			else if (hasEnough)
			{
				int remaining = currentBalance - totalCost;
				_buyBalanceLabel.Text = $"Hiện có: {currentBalance:N0} {unit}  ·  Còn lại: {remaining:N0} {unit}";
				_buyBalanceLabel.AddThemeColorOverride("font_color", ColorModalMutedText);
			}
			else
			{
				_buyBalanceLabel.Text = $"Hiện có: {currentBalance:N0} {unit} (Thiếu {totalCost - currentBalance:N0} {unit})";
				_buyBalanceLabel.AddThemeColorOverride("font_color", ColorModalErrorText);
			}
		}
	}

	private void CloseBuyModal()
	{
		AnimateModalClose(_buyModal, _buyDialogBox, ref _buyModalTween);
	}

	private void ConfirmPendingPurchase()
	{
		if (_isPurchaseBusy || _pendingEntry == null || _data == null) return;

		var entry = _pendingEntry;
		CurrencyType activeCurrency = entry.Kind == ShopEntryKind.Character ? _pendingUnlockCurrency : entry.Currency;
		int unitPrice = entry.Kind == ShopEntryKind.Character ? _pendingUnlockPrice : entry.Price;
		int qty = entry.Kind == ShopEntryKind.ConsumableItem ? _pendingQuantity : 1;
		int totalPrice = unitPrice * qty;

		if (_data.IsOnlineSession
			&& ApiClient.Instance != null
			&& (entry.Kind == ShopEntryKind.Character
				|| entry.Kind == ShopEntryKind.Skin
				|| entry.Kind == ShopEntryKind.ConsumableItem
				|| (entry.Kind == ShopEntryKind.MarketTrade && entry.MarketListing != null)))
		{
			_ = ConfirmServerShopPurchaseAsync(entry, activeCurrency, unitPrice, qty);
			return;
		}

		bool success = false;
		string successToast = "";

		switch (entry.Kind)
		{
			case ShopEntryKind.Character:
				success = _data.TryUnlockCharacter(entry.CharacterId, activeCurrency, autoSelect: false);
				successToast = $"Đã mở khóa nhân vật {entry.Name}!";
				if (success)
				{
					var unlockedChar = _data.GetCharacter(entry.CharacterId);
					if (unlockedChar != null)
					{
						int cid = entry.CharacterId;
						string unlockedName = entry.Name;
						CharacterUnlockShowcase.Show(this, unlockedChar, () =>
						{
							if (_data != null && _data.SetSelectedCharacter(cid))
							{
								ShowToast($"Đã trang bị nhân vật {unlockedName}!");
							}
						});
					}
				}
				break;

			case ShopEntryKind.ConsumableItem:
				success = _data.TryBuyShopItem(entry.Id, qty, activeCurrency, totalPrice);
				successToast = $"Đã mua {entry.Name} x{qty} (Đang có: x{_data.GetItemQuantity(entry.Id)})";
				break;

			case ShopEntryKind.Skin:
				success = _data.TryBuyShopSkin(entry.Id, activeCurrency, unitPrice);
				successToast = $"Đã mở khóa và trang bị {entry.Name}!";
				break;

			case ShopEntryKind.MarketTrade:
				success = _data.TryExecuteMarketTrade(entry.MarketListing);
				successToast = $"Trao đổi thành công với {entry.Name}!";
				break;
		}

		CloseBuyModal();

		if (success)
		{
			MobileUiHelper.HapticMedium();
			RebuildGrid(animate: false);
			if (entry.Kind != ShopEntryKind.Character) AudioManager.Instance?.PlaySfx("shop", -10f, 0f);
			ShowToast(successToast);
		}
		else if (entry.Kind == ShopEntryKind.MarketTrade && entry.MarketListing != null)
		{
			OpenMarketInsufficientModal(entry.MarketListing);
		}
		else
		{
			string unit = GetCurrencyName(activeCurrency);
			string msg = entry.Kind switch
			{
				ShopEntryKind.Character => $"Bạn không đủ {unit} để mở khóa nhân vật {entry.Name}!",
				ShopEntryKind.Skin => $"Bạn không đủ {unit} để mở khóa trang phục {entry.Name}!",
				_ => $"Bạn không đủ {unit} để mua {entry.Name} (x{qty})!"
			};
			OpenFailModal(totalPrice, msg, activeCurrency, "Tổng thanh toán:");
		}
	}

	private async Task ConfirmServerShopPurchaseAsync(ShopEntry entry, CurrencyType activeCurrency, int unitPrice, int qty = 1)
	{
		var api = ApiClient.Instance;
		if (api == null || _data == null) return;

		_isPurchaseBusy = true;
		string originalBtnText = _buyConfirmBtn?.Text ?? "Mua Ngay";
		if (_buyConfirmBtn != null)
		{
			_buyConfirmBtn.Disabled = true;
			_buyConfirmBtn.Text = "Đang xử lý...";
		}

		try
		{
			if (entry.Kind == ShopEntryKind.Character)
			{
				var res = await api.BuyCharacterAsync(entry.CharacterId, activeCurrency);
				if (!IsInstanceValid(this) || !IsInsideTree()) return;

				CloseBuyModal();
				if (res.Success && res.Data != null)
				{
					MobileUiHelper.HapticMedium();
					_data.ApplyServerCharacterUnlock(res.Data, activeCurrency, autoSelect: false);
					RebuildGrid(animate: false);
					ShowToast($"Đã mở khóa nhân vật {entry.Name}!");
					var unlockedChar = _data.GetCharacter(entry.CharacterId);
					if (unlockedChar != null)
					{
						int cid = entry.CharacterId;
						string unlockedName = entry.Name;
						CharacterUnlockShowcase.Show(this, unlockedChar, () =>
						{
							if (_data != null && _data.SetSelectedCharacter(cid))
							{
								ShowToast($"Đã trang bị nhân vật {unlockedName}!");
							}
						});
					}
				}
				else if (res.StatusCode == 400)
				{
					await RefreshProfileFromServerAsync();
					if (!IsInstanceValid(this) || !IsInsideTree()) return;
					OpenFailModal(unitPrice, res.Message, activeCurrency, "Tổng thanh toán:");
				}
				else
				{
					ShowToast(res.Message);
					if (res.StatusCode == 409)
					{
						_ = RefreshProfileFromServerAsync();
					}
				}
			}
			else if (entry.Kind == ShopEntryKind.Skin)
			{
				var res = await api.BuySkinAsync(entry.Id, activeCurrency);
				if (!IsInstanceValid(this) || !IsInsideTree()) return;

				CloseBuyModal();
				if (res.Success && res.Data != null)
				{
					MobileUiHelper.HapticMedium();
					_data.ApplyServerSkinUnlock(res.Data, activeCurrency, autoEquip: true);
					RebuildGrid(animate: false);
					AudioManager.Instance?.PlaySfx("shop", -10f, 0f);
					ShowToast($"Đã mở khóa và trang bị {entry.Name}!");
				}
				else if (res.StatusCode == 400)
				{
					await RefreshProfileFromServerAsync();
					if (!IsInstanceValid(this) || !IsInsideTree()) return;
					OpenFailModal(unitPrice, res.Message, activeCurrency, "Tổng thanh toán:");
				}
				else
				{
					ShowToast(res.Message);
					if (res.StatusCode == 409)
					{
						_ = RefreshProfileFromServerAsync();
					}
				}
			}
			else if (entry.Kind == ShopEntryKind.ConsumableItem)
			{
				int totalPrice = unitPrice * qty;
				var res = await api.BuyItemAsync(entry.Id, activeCurrency, qty);
				if (!IsInstanceValid(this) || !IsInsideTree()) return;

				CloseBuyModal();
				if (res.Success && res.Data != null)
				{
					MobileUiHelper.HapticMedium();
					_data.ApplyServerItemBought(res.Data, activeCurrency);
					RebuildGrid(animate: false);
					AudioManager.Instance?.PlaySfx("shop", -10f, 0f);
					ShowToast($"Đã mua {entry.Name} x{qty} (Đang có: x{_data.GetItemQuantity(entry.Id)})");
				}
				else if (res.StatusCode == 400)
				{
					await RefreshProfileFromServerAsync();
					if (!IsInstanceValid(this) || !IsInsideTree()) return;
					OpenFailModal(totalPrice, res.Message, activeCurrency, "Tổng thanh toán:");
				}
				else
				{
					ShowToast(string.IsNullOrWhiteSpace(res.Message) ? "Không thể mua vật phẩm lúc này!" : res.Message);
				}
			}
			else if (entry.Kind == ShopEntryKind.MarketTrade && entry.MarketListing != null)
			{
				var listing = entry.MarketListing;
				var res = await api.BuyMarketListingAsync(listing.Id);
				if (!IsInstanceValid(this) || !IsInsideTree()) return;

				CloseBuyModal();
				if (res.Success && res.Data != null)
				{
					MobileUiHelper.HapticMedium();
					_data.ApplyServerMarketListingBought(res.Data);
					_serverMarketListings.RemoveAll(x => x.Id == listing.Id);
					RebuildGrid(animate: false);
					AudioManager.Instance?.PlaySfx("shop", -10f, 0f);
					ShowToast($"Trao đổi thành công với {entry.Name}!");
				}
				else if (res.StatusCode == 400)
				{
					await RefreshProfileFromServerAsync();
					if (!IsInstanceValid(this) || !IsInsideTree()) return;
					if (GetTradeAssetOwned(listing.GiveType, listing.GiveItemId) < listing.GiveAmount)
					{
						OpenMarketInsufficientModal(listing);
					}
					else
					{
						ShowToast(string.IsNullOrWhiteSpace(res.Message) ? "Không thể hoàn tất giao dịch!" : res.Message);
					}
				}
				else
				{
					ShowToast(string.IsNullOrWhiteSpace(res.Message) ? "Không thể hoàn tất giao dịch!" : res.Message);
					if (res.StatusCode == 409 || res.StatusCode == 404)
					{
						_ = LoadServerMarketListingsAsync();
					}
				}
			}
		}
		finally
		{
			_isPurchaseBusy = false;
			if (IsInstanceValid(_buyConfirmBtn))
			{
				_buyConfirmBtn.Disabled = false;
				_buyConfirmBtn.Text = originalBtnText;
			}
		}
	}

	private async Task RefreshProfileFromServerAsync()
	{
		var api = ApiClient.Instance;
		if (api == null || _data == null) return;
		var profileRes = await api.GetFullProfileAsync();
		if (!IsInstanceValid(this) || !IsInsideTree()) return;
		if (profileRes.Success && profileRes.Data?.Profile != null)
		{
			_data.ApplyServerProfile(profileRes.Data);
			RebuildGrid(animate: false);
		}
	}

	private void OpenMarketInsufficientModal(MarketTradeListing listing)
	{
		if (listing.GiveType == TradeAssetType.Gold || listing.GiveType == TradeAssetType.Rau)
		{
			CurrencyType cur = listing.GiveType == TradeAssetType.Rau ? CurrencyType.Rau : CurrencyType.Gold;
			OpenFailModal(listing.GiveAmount, $"Bạn không đủ {GetCurrencyName(cur)} để trao đổi với {listing.SellerName}!", cur, "Cần đưa:");
			return;
		}

		if (_failModal == null) return;

		int owned = GetTradeAssetOwned(listing.GiveType, listing.GiveItemId);
		int missing = Mathf.Max(0, listing.GiveAmount - owned);
		string itemName = GetItemDisplayName(listing.GiveItemId);

		_failRedirectTab = ShopTab.Items;
		if (_failTitleLabel != null) _failTitleLabel.Text = "Thiếu vật phẩm trao đổi";
		if (_failMessageLabel != null) _failMessageLabel.Text = $"Bạn chưa có đủ {itemName} để trao đổi với {listing.SellerName}!";
		if (_failCostLabel != null) _failCostLabel.Text = "Cần đưa:";
		if (_failCostValue != null) _failCostValue.Text = $"{listing.GiveAmount:N0} {itemName}";
		if (_failCurrentValue != null) _failCurrentValue.Text = $"{owned:N0} {itemName}";
		if (_failMissingValue != null) _failMissingValue.Text = $"{missing:N0} {itemName}";
		if (_failActionBtn != null)
		{
			_failActionBtn.Visible = true;
			_failActionBtn.Text = "Mua Vật phẩm";
		}

		AnimateModalOpen(_failModal, _failDialogBox, ref _failModalTween);
	}

	private void OpenFailModal(int price, string message, CurrencyType currency, string costTitle)
	{
		AudioManager.Instance?.PlaySfx("error", -10f, 0f);
		if (_failModal == null) return;

		int balance = GetBalance(currency);
		int missing = Mathf.Max(0, price - balance);
		string unit = GetCurrencyName(currency);

		if (_failTitleLabel != null) _failTitleLabel.Text = currency == CurrencyType.Rau ? "Không đủ Rau" : "Không đủ Vàng";
		if (_failMessageLabel != null) _failMessageLabel.Text = message;
		if (_failCostLabel != null) _failCostLabel.Text = costTitle;
		if (_failCostValue != null) _failCostValue.Text = $"{price:N0} {unit}";
		if (_failCurrentValue != null) _failCurrentValue.Text = $"{balance:N0} {unit}";
		if (_failMissingValue != null) _failMissingValue.Text = $"{missing:N0} {unit}";
		if (_failActionBtn != null)
		{
			_failActionBtn.Visible = false;
		}

		AnimateModalOpen(_failModal, _failDialogBox, ref _failModalTween);
	}

	private void CloseFailModal()
	{
		AnimateModalClose(_failModal, _failDialogBox, ref _failModalTween);
	}

	private void OnGoToRedirectTabClicked()
	{
		CloseFailModal();
		SwitchTab(_failRedirectTab);
	}

	private void OpenPostTradeModal()
	{
		if (_data == null || _postModal == null) return;

		_offerItemIds.Clear();
		_offerItemOption?.Clear();

		foreach (var item in GameCatalog.Consumables)
		{
			int qty = _data.GetItemQuantity(item.Id);
			if (qty > 0)
			{
				_offerItemIds.Add(item.Id);
				_offerItemOption?.AddItem($"{item.Name} (Có: x{qty})");
			}
		}

		if (_offerItemIds.Count == 0)
		{
			ShowToast("Túi vật phẩm đang trống — hãy mua vật phẩm ở mục Vật phẩm trước!");
			return;
		}

		_wantTargets.Clear();
		_wantOption?.Clear();
		_wantTargets.Add((TradeAssetType.Gold, null, "Vàng"));
		_wantOption?.AddItem("Vàng");
		_wantTargets.Add((TradeAssetType.Rau, null, "Rau"));
		_wantOption?.AddItem("Rau");

		foreach (var item in GameCatalog.Consumables)
		{
			_wantTargets.Add((TradeAssetType.Item, item.Id, item.Name));
			_wantOption?.AddItem(item.Name);
		}

		if (_offerItemOption != null) _offerItemOption.Selected = 0;
		if (_wantOption != null) _wantOption.Selected = 0;
		StripDropdownRadioCircles(_offerItemOption);
		StripDropdownRadioCircles(_wantOption);

		ResetPostOfferQty();
		ResetPostWantAmount();
		AnimateModalOpen(_postModal, _postDialogBox, ref _postModalTween);
	}

	private void ClosePostTradeModal()
	{
		AnimateModalClose(_postModal, _postDialogBox, ref _postModalTween);
	}

	private void ResetPostOfferQty()
	{
		_postOfferQty = 1;
		UpdatePostOfferQtyUI();
	}

	private void AdjustPostOfferQty(int delta)
	{
		int maxQty = GetSelectedPostOfferMaxQty();
		_postOfferQty = Mathf.Clamp(_postOfferQty + delta, 1, Mathf.Max(1, maxQty));
		UpdatePostOfferQtyUI();
	}

	private int GetSelectedPostOfferMaxQty()
	{
		if (_data == null || _offerItemOption == null) return 1;
		int idx = _offerItemOption.Selected;
		if (idx < 0 || idx >= _offerItemIds.Count) return 1;
		return Mathf.Max(1, _data.GetItemQuantity(_offerItemIds[idx]));
	}

	private void UpdatePostOfferQtyUI()
	{
		int maxQty = GetSelectedPostOfferMaxQty();
		if (_offerTitleLabel != null)
		{
			_offerTitleLabel.Text = maxQty <= 1
				? "Vật phẩm bạn đem đổi (Hiện có: x1):"
				: $"Vật phẩm bạn đem đổi (Tối đa: x{maxQty}):";
		}
		if (_offerQtyLabel != null) _offerQtyLabel.Text = $"x{_postOfferQty}";
		if (_offerMinusBtn != null) _offerMinusBtn.Disabled = _postOfferQty <= 1;
		if (_offerPlusBtn != null) _offerPlusBtn.Disabled = _postOfferQty >= maxQty;
	}

	private void ResetPostWantAmount()
	{
		if (_wantOption == null || _wantOption.Selected < 0 || _wantOption.Selected >= _wantTargets.Count)
		{
			_postWantAmount = 200;
		}
		else
		{
			_postWantAmount = _wantTargets[_wantOption.Selected].Type switch
			{
				TradeAssetType.Gold => 200,
				TradeAssetType.Rau => 50,
				_ => 1
			};
		}
		UpdatePostWantAmountUI();
	}

	private void AdjustPostWantAmount(int direction)
	{
		if (_wantOption == null || _wantOption.Selected < 0 || _wantOption.Selected >= _wantTargets.Count) return;

		var targetType = _wantTargets[_wantOption.Selected].Type;
		int step = targetType switch
		{
			TradeAssetType.Gold => 50,
			TradeAssetType.Rau => 10,
			_ => 1
		};
		int minVal = step;
		int maxVal = targetType == TradeAssetType.Item ? 20 : 10000;

		_postWantAmount = Mathf.Clamp(_postWantAmount + direction * step, minVal, maxVal);
		UpdatePostWantAmountUI();
	}

	private void UpdatePostWantAmountUI()
	{
		if (_wantOption == null || _wantOption.Selected < 0 || _wantOption.Selected >= _wantTargets.Count) return;

		var targetType = _wantTargets[_wantOption.Selected].Type;
		int step = targetType switch { TradeAssetType.Gold => 50, TradeAssetType.Rau => 10, _ => 1 };
		if (_wantTitleLabel != null)
		{
			_wantTitleLabel.Text = targetType == TradeAssetType.Item
				? "Bạn muốn nhận lại (Tối đa: x20):"
				: $"Bạn muốn nhận lại (Mỗi bước ±{step:N0}):";
		}
		if (_wantAmountLabel != null)
		{
			_wantAmountLabel.Text = targetType == TradeAssetType.Item ? $"x{_postWantAmount}" : $"{_postWantAmount:N0}";
		}
		int minVal = step;
		int maxVal = targetType == TradeAssetType.Item ? 20 : 10000;
		if (_wantMinusBtn != null) _wantMinusBtn.Disabled = _postWantAmount <= minVal;
		if (_wantPlusBtn != null) _wantPlusBtn.Disabled = _postWantAmount >= maxVal;
	}

	/// <summary>
	/// Gọi từ LobbyScreen khi nhận sự kiện WebSocket market_listing_sold để gỡ sạp đã bán và đồng bộ túi đồ người bán ngay lập tức.
	/// </summary>
	public void NotifyRealtimeMarketListingSold(string listingId, bool refreshProfile = false)
	{
		if (!IsInstanceValid(this) || !IsInsideTree()) return;
		if (!string.IsNullOrWhiteSpace(listingId))
		{
			_serverMarketListings.RemoveAll(x => string.Equals(x.Id, listingId, StringComparison.Ordinal));
		}
		if (refreshProfile)
		{
			_ = RefreshProfileFromServerAsync();
		}
		if (_currentTab == ShopTab.Market)
		{
			RebuildGrid(animate: false);
		}
	}

	private void PublishPlayerTrade()
	{
		if (_isMarketActionBusy || _data == null || _offerItemOption == null || _wantOption == null) return;

		int offerIdx = _offerItemOption.Selected;
		int wantIdx = _wantOption.Selected;
		if (offerIdx < 0 || offerIdx >= _offerItemIds.Count || wantIdx < 0 || wantIdx >= _wantTargets.Count) return;

		string giveItemId = _offerItemIds[offerIdx];
		var wantTarget = _wantTargets[wantIdx];

		if (wantTarget.Type == TradeAssetType.Item && wantTarget.ItemId == giveItemId)
		{
			ShowToast("Hãy chọn vật phẩm hoặc tiền tệ khác với món bạn đang đem đổi!");
			return;
		}

		string giveSummary = FormatTradeAsset(TradeAssetType.Item, giveItemId, _postOfferQty);
		string wantSummary = FormatTradeAsset(wantTarget.Type, wantTarget.ItemId, _postWantAmount);
		var giveIcon = LoadIcon(GetTradeAssetIconPath(TradeAssetType.Item, giveItemId));

		MobileUiHelper.ShowConfirmDialog(
			this,
			"Xác nhận đăng sạp",
			$"Bạn muốn đưa {giveSummary} lên Chợ phiên để đổi lấy {wantSummary}?",
			"Đăng sạp",
			() => ExecutePublishPlayerTrade(giveItemId, _postOfferQty, wantTarget.Type, wantTarget.ItemId, _postWantAmount),
			cancelText: "Xem lại",
			icon: giveIcon);
	}

	private void ExecutePublishPlayerTrade(
		string giveItemId,
		int offerQty,
		TradeAssetType wantType,
		string wantItemId,
		int wantAmount)
	{
		if (_isMarketActionBusy || _data == null) return;

		if (_data.IsOnlineSession && ApiClient.Instance != null)
		{
			_ = PublishServerMarketListingAsync(giveItemId, offerQty, wantType, wantItemId, wantAmount);
			return;
		}

		if (_data.TryPostPlayerMarketListing(giveItemId, offerQty, wantType, wantItemId, wantAmount))
		{
			ClosePostTradeModal();
			RebuildGrid(animate: false);
			ShowToast("Đã đăng sạp lên Chợ phiên!");
		}
	}

	private async Task LoadServerMarketListingsAsync()
	{
		var api = ApiClient.Instance;
		if (api == null || _isLoadingServerMarket) return;

		_isLoadingServerMarket = true;
		if (_currentTab == ShopTab.Market && _serverMarketListings.Count == 0)
		{
			RebuildGrid(animate: false);
		}

		try
		{
			var res = await api.GetMarketListingsAsync(onlyMine: false, page: 1, limit: 50);
			if (!IsInstanceValid(this) || !IsInsideTree()) return;

			if (res.Success && res.Data?.Items != null)
			{
				_serverMarketListings.Clear();
				foreach (var dto in res.Data.Items)
				{
					var mapped = PlayerDataManager.MapServerMarketListing(dto);
					if (mapped != null) _serverMarketListings.Add(mapped);
				}
			}
			else if (!string.IsNullOrWhiteSpace(res.Message))
			{
				ShowToast(res.Message);
			}
		}
		finally
		{
			_isLoadingServerMarket = false;
			if (IsInstanceValid(this) && IsInsideTree() && _currentTab == ShopTab.Market)
			{
				RebuildGrid(animate: false);
			}
		}
	}

	private async Task PublishServerMarketListingAsync(
		string giveItemId,
		int giveAmount,
		TradeAssetType receiveType,
		string receiveItemId,
		int receiveAmount)
	{
		var api = ApiClient.Instance;
		if (api == null || _data == null) return;

		_isMarketActionBusy = true;
		string originalBtnText = _postPublishBtn?.Text ?? "Đăng sạp";
		if (_postPublishBtn != null)
		{
			_postPublishBtn.Disabled = true;
			_postPublishBtn.Text = "Đang đăng...";
		}

		try
		{
			var res = await api.CreateMarketListingAsync(
				TradeAssetType.Item,
				giveItemId,
				giveAmount,
				receiveType,
				receiveItemId,
				receiveAmount);
			if (!IsInstanceValid(this) || !IsInsideTree()) return;

			if (res.Success && res.Data != null)
			{
				_data.ApplyServerMarketListingCreated(res.Data);
				var mapped = PlayerDataManager.MapServerMarketListing(res.Data);
				if (mapped != null) _serverMarketListings.Insert(0, mapped);
				ClosePostTradeModal();
				RebuildGrid(animate: false);
				ShowToast("Đã đăng sạp lên Chợ phiên!");
			}
			else
			{
				ShowToast(string.IsNullOrWhiteSpace(res.Message) ? "Không thể đăng sạp lúc này!" : res.Message);
			}
		}
		finally
		{
			_isMarketActionBusy = false;
			if (IsInstanceValid(_postPublishBtn))
			{
				_postPublishBtn.Disabled = false;
				_postPublishBtn.Text = originalBtnText;
			}
		}
	}

	private async Task CancelServerMarketListingAsync(string listingId)
	{
		var api = ApiClient.Instance;
		if (api == null || _data == null || string.IsNullOrWhiteSpace(listingId)) return;

		_isMarketActionBusy = true;
		try
		{
			var res = await api.CancelMarketListingAsync(listingId);
			if (!IsInstanceValid(this) || !IsInsideTree()) return;

			if (res.Success && res.Data != null)
			{
				_data.ApplyServerMarketListingCancelled(res.Data);
				_serverMarketListings.RemoveAll(x => x.Id == listingId);
				RebuildGrid(animate: false);
				ShowToast("Đã thu hồi vật phẩm về túi đồ!");
			}
			else
			{
				ShowToast(string.IsNullOrWhiteSpace(res.Message) ? "Không thể thu hồi sạp hàng!" : res.Message);
				if (res.StatusCode == 409 || res.StatusCode == 404)
				{
					_ = LoadServerMarketListingsAsync();
				}
			}
		}
		finally
		{
			_isMarketActionBusy = false;
		}
	}

	private void ShowToast(string message)
	{
		if (_toastBanner != null) _toastBanner.Visible = false;
		MobileUiHelper.ShowCenterToast(this, message);
	}

	private void AnimateModalOpen(Control modalRoot, Control dialogBox, ref Tween activeTween)
	{
		if (modalRoot == null) return;

		activeTween?.Kill();
		modalRoot.Visible = true;
		modalRoot.Modulate = new Color(1, 1, 1, 0);

		if (dialogBox != null)
		{
			if (!_modalBaseScales.TryGetValue(dialogBox, out var baseScale))
			{
				baseScale = dialogBox.Scale;
				_modalBaseScales[dialogBox] = baseScale;
			}

			dialogBox.PivotOffset = dialogBox.Size / 2f;
			dialogBox.Scale = baseScale * 0.85f;
		}

		var tween = CreateTween().SetParallel(true);
		tween.TweenProperty(modalRoot, "modulate:a", 1.0f, 0.18f)
			.SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.Out);

		if (dialogBox != null)
		{
			tween.TweenProperty(dialogBox, "scale", _modalBaseScales[dialogBox], 0.22f)
				.SetTrans(Tween.TransitionType.Back).SetEase(Tween.EaseType.Out);
		}

		activeTween = tween;
	}

	private void AnimateModalClose(Control modalRoot, Control dialogBox, ref Tween activeTween)
	{
		if (modalRoot == null || !modalRoot.Visible) return;

		activeTween?.Kill();
		var tween = CreateTween().SetParallel(true);
		tween.TweenProperty(modalRoot, "modulate:a", 0.0f, 0.15f)
			.SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.In);

		if (dialogBox != null)
		{
			Vector2 baseScale = _modalBaseScales.TryGetValue(dialogBox, out var saved) ? saved : dialogBox.Scale;
			tween.TweenProperty(dialogBox, "scale", baseScale * 0.85f, 0.15f)
				.SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.In);
		}

		tween.Chain().TweenCallback(Callable.From(() => modalRoot.Visible = false));
		activeTween = tween;
	}

	private void OnSharedCurrenciesChanged(int coins, int rau)
	{
		_coinBar?.SetCoins(coins, animate: true);
		_rauBar?.SetCoins(rau, animate: true);
		if (_buyModal != null && _buyModal.Visible)
		{
			RefreshBuyModalPricing();
		}
	}

	private void OnInventoryChanged()
	{
		RebuildGrid(animate: false);
	}

	private void OnSelectedCharacterChanged(int _)
	{
		if (_currentTab == ShopTab.Characters)
		{
			RebuildGrid(animate: false);
		}
	}

	private bool IsCharacterUnlocked(int characterId)
	{
		var ch = _data?.GetCharacter(characterId);
		return ch != null ? ch.IsUnlocked : characterId == 0;
	}

	private int GetBalance(CurrencyType currency) =>
		_data != null ? _data.GetBalance(currency) : 0;

	private static string GetCurrencyName(CurrencyType currency) =>
		currency == CurrencyType.Rau ? "Rau" : "Vàng";

	private Texture2D GetCurrencyIcon(CurrencyType currency) =>
		currency == CurrencyType.Rau ? _rauIconTexture : _goldIconTexture;

	private int GetTradeAssetOwned(TradeAssetType type, string itemId) => type switch
	{
		TradeAssetType.Gold => _data?.Coins ?? 0,
		TradeAssetType.Rau => _data?.Rau ?? 0,
		_ => _data?.GetItemQuantity(itemId) ?? 0
	};

	private static string GetItemDisplayName(string itemId) =>
		GameCatalog.FindConsumable(itemId)?.Name ?? itemId;

	private static string FormatTradeAsset(TradeAssetType type, string itemId, int amount) => type switch
	{
		TradeAssetType.Gold => $"{amount:N0} Vàng",
		TradeAssetType.Rau => $"{amount:N0} Rau",
		_ => $"x{amount} {GetItemDisplayName(itemId)}"
	};

	private static string GetTradeAssetIconPath(TradeAssetType type, string itemId) => type switch
	{
		TradeAssetType.Gold => "res://assets/sprites/icons/coin.png",
		TradeAssetType.Rau => "res://assets/sprites/icons/rau.png",
		_ => GameCatalog.FindConsumable(itemId)?.IconPath ?? "res://assets/sprites/icons/battle/icon_item_gift_pouch.png"
	};

	private static Color GetTradeAssetTint(TradeAssetType type, string itemId) => type switch
	{
		TradeAssetType.Gold or TradeAssetType.Rau => Colors.White,
		_ => GameCatalog.FindConsumable(itemId)?.IconTint ?? Colors.White
	};

	private Texture2D LoadIcon(string path)
	{
		if (string.IsNullOrEmpty(path)) return null;
		if (path.StartsWith(RemoteAssetCache.RemotePrefix, StringComparison.Ordinal))
			return RemoteAssetCache.LoadTexture(path);
		if (_iconCache.TryGetValue(path, out var cached)) return cached;

		var loaded = RemoteAssetCache.LoadTexture(path);
		if (loaded != null) _iconCache[path] = loaded;
		return loaded;
	}
}
