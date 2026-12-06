#nullable enable

namespace BluffHouse.Core
{
    /// <summary>角色头部饰品槽位的可选样式。</summary>
    public enum HatVariant
    {
        /// <summary>不佩戴头部饰品。</summary>
        None,
        /// <summary>带对比色帽带的高礼帽。</summary>
        TopHat,
        /// <summary>带前帽舌的圆帽。</summary>
        Cap,
        /// <summary>斜戴贝雷帽。</summary>
        Beret,
        /// <summary>向外弯曲的双角。</summary>
        Horns,
        /// <summary>带齿尖和宝石的冠冕。</summary>
        Crown
    }

    /// <summary>角色背部翅膀槽位的可选样式。</summary>
    public enum WingVariant
    {
        /// <summary>不装备翅膀。</summary>
        None,
        /// <summary>带尖角和翼膜的蝙蝠翅膀。</summary>
        BatWings,
        /// <summary>多层羽片组成的天使翅膀。</summary>
        AngelWings,
        /// <summary>带关节与装甲板的机械翅膀。</summary>
        MechanicalWings
    }

    /// <summary>角色眼部槽位的可选样式。</summary>
    public enum EyeVariant
    {
        /// <summary>双圆形发光眼。</summary>
        RoundGlow,
        /// <summary>横向发光面罩。</summary>
        VisorGlow,
        /// <summary>一只猫瞳搭配一只眯眼。</summary>
        WinkCat,
        /// <summary>带镜框的单片眼镜。</summary>
        Monocle
    }

    /// <summary>角色上装槽位的可选样式。</summary>
    public enum TopVariant
    {
        /// <summary>带翻领和纽扣的马甲。</summary>
        Vest,
        /// <summary>带领扣的披风。</summary>
        Cape,
        /// <summary>带兜帽和前袋的连帽衫。</summary>
        Hoodie,
        /// <summary>带成对衣摆的长风衣。</summary>
        TrenchCoat
    }

    /// <summary>与渲染引擎无关的 RGBA 调色值。</summary>
    public readonly struct ColorRgba
    {
        /// <summary>初始化颜色的红绿蓝与透明度分量。</summary>
        public ColorRgba(float r, float g, float b, float a = 1f)
        {
            R = r;
            G = g;
            B = b;
            A = a;
        }

        /// <summary>红色分量。</summary>
        public float R { get; }
        /// <summary>绿色分量。</summary>
        public float G { get; }
        /// <summary>蓝色分量。</summary>
        public float B { get; }
        /// <summary>透明度分量。</summary>
        public float A { get; }
    }

    /// <summary>角色四个独立槽位的不可变装配组合。</summary>
    public readonly struct CharacterLoadout
    {
        /// <summary>以给定的四种样式创建装配组合。</summary>
        public CharacterLoadout(HatVariant hat, WingVariant wing, EyeVariant eye, TopVariant top)
        {
            Hat = hat;
            Wing = wing;
            Eye = eye;
            Top = top;
        }

        /// <summary>头部饰品样式。</summary>
        public HatVariant Hat { get; }
        /// <summary>翅膀样式。</summary>
        public WingVariant Wing { get; }
        /// <summary>眼部样式。</summary>
        public EyeVariant Eye { get; }
        /// <summary>上装样式。</summary>
        public TopVariant Top { get; }

        /// <summary>返回更换头部饰品后的组合。</summary>
        public CharacterLoadout WithHat(HatVariant hat) => new CharacterLoadout(hat, Wing, Eye, Top);
        /// <summary>返回更换翅膀后的组合。</summary>
        public CharacterLoadout WithWing(WingVariant wing) => new CharacterLoadout(Hat, wing, Eye, Top);
        /// <summary>返回更换眼部样式后的组合。</summary>
        public CharacterLoadout WithEye(EyeVariant eye) => new CharacterLoadout(Hat, Wing, eye, Top);
        /// <summary>返回更换上装后的组合。</summary>
        public CharacterLoadout WithTop(TopVariant top) => new CharacterLoadout(Hat, Wing, Eye, top);
    }

    /// <summary>定义裸头站姿高度、躯干比例和可辨识剪影的体型规格。</summary>
    public readonly struct CharacterBodySpec
    {
        /// <summary>根据身高、肩宽、躯干厚度、头部比例与剪影标识创建体型。</summary>
        public CharacterBodySpec(float height, float shoulderWidth, float torsoDepth, float headScale, string silhouetteTag)
        {
            Height = height;
            ShoulderWidth = shoulderWidth;
            TorsoDepth = torsoDepth;
            HeadScale = headScale;
            SilhouetteTag = silhouetteTag;
        }

        /// <summary>不含饰品的站姿身高。</summary>
        public float Height { get; }
        /// <summary>躯干肩部的宽度。</summary>
        public float ShoulderWidth { get; }
        /// <summary>躯干的前后厚度。</summary>
        public float TorsoDepth { get; }
        /// <summary>相对于基础头部尺寸的缩放系数。</summary>
        public float HeadScale { get; }
        /// <summary>用于区分体型剪影的稳定标识。</summary>
        public string SilhouetteTag { get; }
    }

    /// <summary>将角色的稳定标识、调色、体型和默认装配汇集为一个不可变预设。</summary>
    public readonly struct CharacterPreset
    {
        /// <summary>创建一个包含完整外观数据的角色预设。</summary>
        public CharacterPreset(string id, string displayKey, ColorRgba primaryColor, ColorRgba secondaryColor,
            ColorRgba accentEmissionColor, CharacterBodySpec body, CharacterLoadout defaultLoadout)
        {
            Id = id;
            DisplayKey = displayKey;
            PrimaryColor = primaryColor;
            SecondaryColor = secondaryColor;
            AccentEmissionColor = accentEmissionColor;
            Body = body;
            DefaultLoadout = defaultLoadout;
        }

        /// <summary>角色的稳定目录标识。</summary>
        public string Id { get; }
        /// <summary>角色显示名使用的本地化键。</summary>
        public string DisplayKey { get; }
        /// <summary>主要服装及轮廓使用的颜色。</summary>
        public ColorRgba PrimaryColor { get; }
        /// <summary>饰边及次要部件使用的颜色。</summary>
        public ColorRgba SecondaryColor { get; }
        /// <summary>眼部和少量点缀的发光基色。</summary>
        public ColorRgba AccentEmissionColor { get; }
        /// <summary>角色体型规格。</summary>
        public CharacterBodySpec Body { get; }
        /// <summary>创建角色时使用的默认装配。</summary>
        public CharacterLoadout DefaultLoadout { get; }
    }
}
