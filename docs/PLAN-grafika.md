# Odjezd! – plán grafiky

## Co brání realistickému vzhledu
1. Všechny textury se počítají z šumu (256–512 px), žádné fotografické.
2. Modely staveb, stromů a domů jsou z kvádrů, kuželů a hrudek.
3. Žádné načítání 3D modelů (kromě vlastního binárního formátu pro 848).
4. Terén je skoro rovný, kopce jsou jen kulisa za okrajem; jedna textura země.
5. Vegetace není: tráva je jen textura, stromy nemají listí ani větve.
6. Okolní světlo je dvoubarevný přechod (bez odrazů od oblohy), jednoduchá mlha.
7. Vozidla se každý snímek posílají z procesoru, mají jeden materiál.
8. Chybí LOD a instancing, takže detail nejde přidávat bez ztráty výkonu.

## Technologie
C#, .NET 9, MonoGame DesktopGL, profil HiDef, vlastní HLSL (shader model 3.0).
Jiný engine není potřeba. Omezení: bez compute a geometry shaderů.

## Kroky
1. (hotovo) Kaskádové stíny, stín pod vozy, profil kolejnic a lože, ořez mimo záběr, detail jen zblízka.
2. Fotografické PBR textury ze souborů (CC0: ambientCG, Poly Haven): štěrk, tráva, hlína, omítka, cihla, tašky, beton, kov.
3. Terén: skutečné kopce a údolí, míchání 4 povrchů podle sklonu a vzdálenosti od trati.
4. Vegetace: stromy z listových karet, keře, trsy trávy; instancing, LOD, pohyb ve větru.
5. Načítání modelů glTF (.glb) pro nádraží, domy, mosty, návěstidla a vozidla (i brejlovec).
6. Obloha a světlo: ambient z oblohy (IBL), výšková mlha, večer a noc.
7. Kabina strojvedoucího a plynulejší kamera.
