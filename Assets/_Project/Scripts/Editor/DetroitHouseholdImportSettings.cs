#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace ProjectHollywood.Editor
{
    public static partial class DetroitHouseholdLibraryBuilder
    {
        // Deliberately explicit: no AssetPostprocessor callback invalidates unrelated imports.
        static void ConfigureSelectedImports()
        {
            var pending=new List<string>();AssetDatabase.StartAssetEditing();
            try
            {
            foreach(string file in Directory.GetFiles(Root+"/Models","*.fbx"))
            {
                var path=file.Replace('\\','/');var importer=(ModelImporter)AssetImporter.GetAtPath(path);
                if(!importer)throw new InvalidOperationException("Model importer unavailable: "+path);
                bool change=importer.importAnimation||importer.importBlendShapes||importer.globalScale!=1||!importer.useFileScale||
                    importer.importNormals!=ModelImporterNormals.Import||importer.importTangents!=ModelImporterTangents.CalculateMikk||
                    importer.generateSecondaryUV||importer.isReadable||importer.materialImportMode!=ModelImporterMaterialImportMode.ImportStandard||importer.userData!="DetroitHouseholdImportProfile.v1";
                if(!change)continue;
                importer.importAnimation=false;importer.importBlendShapes=false;importer.globalScale=1;importer.useFileScale=true;
                importer.importNormals=ModelImporterNormals.Import;importer.importTangents=ModelImporterTangents.CalculateMikk;
                importer.generateSecondaryUV=false;importer.isReadable=false;importer.materialImportMode=ModelImporterMaterialImportMode.ImportStandard;
                importer.userData="DetroitHouseholdImportProfile.v1";AssetDatabase.WriteImportSettingsIfDirty(path);pending.Add(path);
            }
            foreach(string file in Directory.GetFiles(Root+"/Textures"))
            {
                if(file.EndsWith(".meta",StringComparison.OrdinalIgnoreCase))continue;
                var path=file.Replace('\\','/');var importer=(TextureImporter)AssetImporter.GetAtPath(path);
                if(!importer)throw new InvalidOperationException("Texture importer unavailable: "+path);
                bool normal=path.IndexOf("Normal",StringComparison.OrdinalIgnoreCase)>=0;
                bool scalar=path.IndexOf("Metallic",StringComparison.OrdinalIgnoreCase)>=0||path.IndexOf("Roughness",StringComparison.OrdinalIgnoreCase)>=0||path.IndexOf("_AO",StringComparison.OrdinalIgnoreCase)>=0;
                var type=normal?TextureImporterType.NormalMap:TextureImporterType.Default;
                bool change=importer.textureShape!=TextureImporterShape.Texture2D||importer.textureType!=type||importer.sRGBTexture!=(!normal&&!scalar)||importer.maxTextureSize!=1024||
                    !importer.mipmapEnabled||importer.textureCompression!=TextureImporterCompression.Compressed||importer.alphaIsTransparency||importer.userData!="DetroitHouseholdImportProfile.v1";
                if(!change)continue;
                importer.textureShape=TextureImporterShape.Texture2D;importer.textureType=type;importer.sRGBTexture=!normal&&!scalar;importer.maxTextureSize=1024;
                importer.mipmapEnabled=true;importer.wrapMode=TextureWrapMode.Repeat;importer.textureCompression=TextureImporterCompression.Compressed;
                importer.alphaIsTransparency=false;importer.alphaSource=TextureImporterAlphaSource.FromInput;
                importer.userData="DetroitHouseholdImportProfile.v1";AssetDatabase.WriteImportSettingsIfDirty(path);pending.Add(path);
            }
            }
            finally{AssetDatabase.StopAssetEditing();}
            // One dependency refresh for the entire selected batch, rather than a refresh per file.
            if(pending.Count>0)AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
            Debug.Log("[DetroitHousehold] Explicit import settings batch: "+pending.Count+" selected paths, one final refresh.");
        }
        static Texture2D LoadRequiredTexture(string file)
        {
            string path=Root+"/Textures/"+file;
            var texture=AssetDatabase.LoadAssetAtPath<Texture2D>(path);
            if(!texture&&File.Exists(path))
            {AssetDatabase.ImportAsset(path,ImportAssetOptions.ForceSynchronousImport);texture=AssetDatabase.LoadAssetAtPath<Texture2D>(path);}
            if(!texture)throw new InvalidOperationException("Required household texture did not load: "+path+"; asset type="+AssetDatabase.GetMainAssetTypeAtPath(path));
            return texture;
        }
    }
}
#endif
