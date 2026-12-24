"""Bake the reconstructed local body material scene with the original Blender settings."""
import json
from pathlib import Path
import sys

import bpy
import numpy as np
from mathutils import Matrix


def build_material(definition,images,folder):
    material=bpy.data.materials.new(definition['name']);material.use_nodes=True
    tree=material.node_tree;tree.nodes.clear();nodes={}
    for row in definition['nodes']:
        node=tree.nodes.new(row['type']);node.name=row['name'];nodes[row['name']]=node
        for key,value in row['settings'].items():setattr(node,key,value)
        if 'image' in row:
            path=folder/row['image']
            if not path.resolve().is_relative_to(folder.resolve()) or not path.is_file():raise ValueError('Invalid local material image')
            key=(row['image'],row['colorspace'],row['alphaMode'])
            if key not in images:
                image=bpy.data.images.load(str(path),check_existing=False)
                image.colorspace_settings.name=row['colorspace'];image.alpha_mode=row['alphaMode'];images[key]=image
            node.image=images[key]
        for index,value in row['inputs'].items():node.inputs[int(index)].default_value=value
        for index,value in row['outputs'].items():node.outputs[int(index)].default_value=value
    for left,a,right,b in definition['links']:
        tree.links.new(nodes[left].outputs[a],nodes[right].inputs[b])
    return material


def main():
    recipe,materials,output=map(Path,sys.argv[sys.argv.index('--')+1:])
    data=json.loads(recipe.read_text('utf8'));bpy.ops.wm.read_factory_settings(use_empty=True)
    scene=bpy.context.scene
    settings=data['sceneSettings'];scene.display_settings.display_device=settings['displayDevice']
    scene.view_settings.view_transform=settings['viewTransform'];scene.view_settings.look=settings['look']
    scene.view_settings.exposure=settings['exposure'];scene.view_settings.gamma=settings['gamma']
    scene.render.engine='CYCLES';scene.cycles.samples=1;scene.cycles.seed=settings['cyclesSeed'];scene.cycles.device='CPU'
    scene.render.bake.margin_type=settings['bakeMarginType']
    mesh=bpy.data.meshes.new('Locally reconstructed skin charts');mesh.from_pydata(data['vertices'],[],data['faces'])
    obj=bpy.data.objects.new('Locally reconstructed skin charts',mesh);scene.collection.objects.link(obj);obj.matrix_world=Matrix(data['worldMatrix'])
    images={}
    for row in data['materials']:mesh.materials.append(build_material(row,images,materials))
    mesh.polygons.foreach_set('material_index',np.asarray(data['materialIndices'],dtype='i'))
    mesh.polygons.foreach_set('use_smooth',np.asarray(data['smooth'],dtype=bool))
    for name in data['uvOrder']:
        layer=mesh.uv_layers.new(name=name);layer.data.foreach_set('uv',np.asarray(data['uvs'][name],dtype='f').ravel())
    original=data['originalUv'];name=data['bakeUv'];mesh.uv_layers.active=mesh.uv_layers[name];mesh.uv_layers[original].active_render=True
    for attr,row in data['attributes'].items():
        target=mesh.attributes.new(name=attr,type=row['type'],domain=row['domain'])
        target.data.foreach_set(row['property'],np.asarray(row['values'],dtype='f').ravel())
    mesh.update();bpy.ops.object.select_all(action='DESELECT');obj.select_set(True);bpy.context.view_layer.objects.active=obj
    target=bpy.data.images.new('Generated local skin atlas',1024,1024,alpha=False);target.generated_color=(.48,.47,.46,1)
    for material in mesh.materials:
        tree=material.node_tree;uv=tree.nodes.new('ShaderNodeUVMap');uv.uv_map=original
        for tex in list(tree.nodes):
            if tex.type=='TEX_IMAGE' and not tex.inputs['Vector'].is_linked:tree.links.new(uv.outputs[0],tex.inputs['Vector'])
            if tex.type=='TEX_COORD':
                for link in list(tex.outputs['UV'].links):tree.links.new(uv.outputs[0],link.to_socket)
        bake=tree.nodes.new('ShaderNodeTexImage');bake.image=target;tree.nodes.active=bake
    bpy.ops.object.bake(type='DIFFUSE',pass_filter={'COLOR'},margin=6,uv_layer=name)
    target.filepath_raw=str(output);target.file_format='PNG';target.save()
    print('Local skin chart baked',data['actor'],flush=True)


if __name__=='__main__':main()
