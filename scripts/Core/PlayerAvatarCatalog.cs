using System.Collections.Generic;
using Godot;

namespace MarketMobile.Core;

/// <summary>
/// Danh mục 20 ảnh đại diện thương lái dùng chung cho ProfileModal, AvatarPicker và Lobby.
/// </summary>
public static class PlayerAvatarCatalog
{
	public readonly struct AvatarInfo
	{
		public readonly int Index;
		public readonly string Name;
		public readonly string TexturePath;

		public AvatarInfo(int index, string name, string texturePath)
		{
			Index = index;
			Name = name;
			TexturePath = texturePath;
		}
	}

	private const string BaseDir = "res://assets/sprites/ui/avarta_modal_profile/avatars/";

	public static readonly AvatarInfo[] Avatars =
	{
		new(0,  "Mèo Ngầu",            BaseDir + "avatar_01_meo_ngau.png"),
		new(1,  "Shiba Ngố",           BaseDir + "avatar_02_shiba_ngo.png"),
		new(2,  "Vịt Nón Lá",          BaseDir + "avatar_03_vit_non_la.png"),
		new(3,  "Ếch Hoảng Hốt",       BaseDir + "avatar_04_ech_hoang_hot.png"),
		new(4,  "Heo Ngủ Gật",         BaseDir + "avatar_05_heo_ngu_gat.png"),
		new(5,  "Gà Trống Quạu",       BaseDir + "avatar_06_ga_trong_quau.png"),
		new(6,  "Capybara Quýt",       BaseDir + "avatar_07_capybara_quyt.png"),
		new(7,  "Thỏ Cà Rốt",          BaseDir + "avatar_08_tho_ca_rot.png"),
		new(8,  "Gấu Trúc Cà Phê",     BaseDir + "avatar_09_gau_truc_cafe.png"),
		new(9,  "Khủng Long Con",      BaseDir + "avatar_10_khung_long_con.png"),
		new(10, "Husky Ngơ",           BaseDir + "avatar_11_husky_lac.png"),
		new(11, "Khỉ Tai Nghe",        BaseDir + "avatar_12_khi_tai_nghe.png"),
		new(12, "Mèo Đen Sốc",         BaseDir + "avatar_13_meo_den_soc.png"),
		new(13, "Cáo Tinh Nghịch",     BaseDir + "avatar_14_cao_tinh_nghich.png"),
		new(14, "Cánh Cụt Quàng Khăn", BaseDir + "avatar_15_canh_cut_khan.png"),
		new(15, "Rái Cá Ôm Cá",        BaseDir + "avatar_16_rai_ca_om_ca.png"),
		new(16, "Bò Sữa Nhai Cỏ",      BaseDir + "avatar_17_bo_sua_nhai_co.png"),
		new(17, "Cú Mèo Ngái Ngủ",     BaseDir + "avatar_18_cu_meo_ngai_ngu.png"),
		new(18, "Rùa Mũ Bảo Hiểm",     BaseDir + "avatar_19_rua_mu_bao_hiem.png"),
		new(19, "Hamster Phồng Má",    BaseDir + "avatar_20_hamster_phong_ma.png")
	};

	public static int Count => Avatars.Length;

	private static readonly Dictionary<int, Texture2D> TextureCache = new();

	public static int ClampIndex(int index) =>
		Avatars.Length > 0 ? Mathf.Clamp(index, 0, Avatars.Length - 1) : 0;

	public static AvatarInfo GetInfo(int index) => Avatars[ClampIndex(index)];

	public static Texture2D GetTexture(int index)
	{
		int clamped = ClampIndex(index);
		if (TextureCache.TryGetValue(clamped, out var cached) && cached != null)
		{
			return cached;
		}

		var tex = GD.Load<Texture2D>(Avatars[clamped].TexturePath);
		if (tex != null)
		{
			TextureCache[clamped] = tex;
		}
		return tex;
	}
}
