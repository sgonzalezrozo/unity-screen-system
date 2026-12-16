using System.Collections.Generic;
using NUnit.Framework;
using ScreenSystem.Editor;
using UnityEngine;

namespace ScreenSystem.Tests
{
    public class ScreenIdsGeneratorTests
    {
        private readonly List<Object> created = new();

        [TearDown]
        public void TearDown()
        {
            foreach (Object obj in created)
                Object.DestroyImmediate(obj);
            created.Clear();
        }

        private ScreenDefinition Screen(string name, string id, ScreenType type = ScreenType.Fullscreen)
        {
            ScreenDefinition screen = ScriptableObject.CreateInstance<ScreenDefinition>();
            screen.ScreenName = name;
            screen.ScreenId = id;
            screen.ScreenType = type;
            created.Add(screen);
            return screen;
        }

        [Test]
        public void EachScreenBecomesAConstantNamedAfterItWithItsId()
        {
            string code = ScreenIdsGenerator.Generate(new[] { Screen("ShopMain", "Shop_ShopMain"), Screen("ShopModal", "Shop_ShopModal", ScreenType.Modal) });

            StringAssert.Contains("public static class ScreenIds", code);
            StringAssert.Contains("public const string ShopMain = \"Shop_ShopMain\";", code);
            StringAssert.Contains("public const string ShopModal = \"Shop_ShopModal\";", code);
            StringAssert.Contains("/// <summary>Modal</summary>", code);
        }

        [Test]
        public void OutputIsStableWhateverTheRegistryOrder()
        {
            ScreenDefinition a = Screen("Alpha", "F_Alpha"), b = Screen("Beta", "F_Beta");

            Assert.AreEqual(ScreenIdsGenerator.Generate(new[] { a, b }), ScreenIdsGenerator.Generate(new[] { b, a }));
        }

        [Test]
        public void DuplicateNamesGetASuffixAndScreensWithoutIdAreSkipped()
        {
            string code = ScreenIdsGenerator.Generate(new[] { Screen("Main", "Shop_Main"), Screen("Main", "Ligas_Main"), Screen("NoId", "") });

            StringAssert.Contains("public const string Main = \"Ligas_Main\";", code);
            StringAssert.Contains("public const string Main_2 = \"Shop_Main\";", code);
            StringAssert.DoesNotContain("NoId", code);
        }

        private static ScreenIdsGenerator.DeclaredScreen Declared(string name, string id)
            => new() { name = name, id = id };

        [Test]
        public void ADeclaredScreenHasItsConstantBeforeItExists()
        {
            string code = ScreenIdsGenerator.Generate(new[] { Screen("Home", "Home_Home") }, new[] { Declared("Store", "Store_Store") });

            StringAssert.Contains("public const string Home = \"Home_Home\";", code);
            StringAssert.Contains("/// <summary>Declared, not created yet</summary>", code);
            StringAssert.Contains("public const string Store = \"Store_Store\";", code);
        }

        [Test]
        public void ACreatedScreenReplacesItsDeclarationWithTheSameConstant()
        {
            ScreenIdsGenerator.DeclaredScreen[] declared = { Declared("Home", "Home_Home"), Declared("Store", "Store_Store") };
            string before = ScreenIdsGenerator.Generate(new ScreenDefinition[0], declared);
            string after = ScreenIdsGenerator.Generate(new[] { Screen("Store", "Store_Store") }, declared);

            StringAssert.Contains("public const string Store = \"Store_Store\";", before);
            StringAssert.Contains("public const string Store = \"Store_Store\";", after);
            StringAssert.DoesNotContain("Store_2", after);
            StringAssert.Contains("/// <summary>Fullscreen</summary>", after);
        }

        [Test]
        public void DeclarationsWithoutIdOrRepeatedAreSkipped()
        {
            string code = ScreenIdsGenerator.Generate(new ScreenDefinition[0], new[] { Declared("A", "F_A"), Declared("A", "F_A"), Declared("B", "") });

            StringAssert.Contains("public const string A = \"F_A\";", code);
            StringAssert.DoesNotContain("A_2", code);
            StringAssert.DoesNotContain(" B ", code);
        }

        [Test]
        public void TheDeclaredFileIsNextToScreenIds()
        {
            Assert.AreEqual("Assets/Client/ScreenIds.declared.json", ScreenIdsGenerator.DeclaredPath("Assets/Client/ScreenIds.cs"));
        }

        [TestCase("ShopMain", "ShopMain")]
        [TestCase("Shop Main", "Shop_Main")]
        [TestCase("2Players", "_2Players")]
        [TestCase("class", "@class")]
        [TestCase("Shop-Detail", "Shop_Detail")]
        public void NamesBecomeValidIdentifiers(string name, string expected)
        {
            Assert.AreEqual(expected, ScreenIdsGenerator.Identifier(name));
        }
    }
}
