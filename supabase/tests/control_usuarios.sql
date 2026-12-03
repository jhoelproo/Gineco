begin;

insert into gineco_privado.alias_cuenta(exequatur) values ('med-001'), ('med-002'), ('pendiente');
insert into auth.users(id, email, raw_app_meta_data)
select gen_random_uuid(), correo, jsonb_build_object('gineco', jsonb_build_object(
    'exequatur', upper(exequatur), 'nombre', 'Médica ficticia ' || exequatur, 'administrador', exequatur = 'med-002'))
from gineco_privado.alias_cuenta where exequatur <> 'pendiente';

do $$
declare rol text;
begin
    foreach rol in array array['anon', 'authenticated'] loop
        if has_function_privilege(rol, 'public.gineco_listar_cuentas()', 'EXECUTE')
            or has_function_privilege(rol, 'public.gineco_datos_cuenta(text)', 'EXECUTE')
            or has_function_privilege(rol, 'public.gineco_editar_datos_cuenta(text,text,text,text)', 'EXECUTE')
            or has_function_privilege(rol, 'gineco_privado.datos_cuentas(text)', 'EXECUTE')
            or has_table_privilege(rol, 'gineco_privado.alias_cuenta_anterior', 'SELECT, INSERT, DELETE') then
            raise exception 'El rol % obtuvo acceso a cuentas privadas', rol;
        end if;
    end loop;
end $$;

set local role service_role;
do $$
declare correo text := public.gineco_alias_cuenta('med-001', false);
declare uid uuid := public.gineco_usuario_de_alias(correo);
declare datos jsonb;
begin
    if jsonb_array_length(public.gineco_listar_cuentas()) <> 2
        or public.gineco_datos_cuenta(null) is not null
        or public.gineco_datos_cuenta('inexistente') is not null then
        raise exception 'El listado incluye datos ajenos o cuentas sin acceso';
    end if;
    if public.gineco_editar_datos_cuenta('pendiente','med-003','MED-003','Nombre') <> 404
        or public.gineco_editar_datos_cuenta('med-001','med-002','MED-002','Nombre') <> 409
        or public.gineco_editar_datos_cuenta('med-001','med-003','MED-003',' ') <> 400
        or public.gineco_editar_datos_cuenta('med-001','med-003','error','Nombre') <> 400 then
        raise exception 'Las validaciones de edición no conservaron el estado anterior';
    end if;
    if public.gineco_editar_datos_cuenta('med-001','med-003','MED-003','Médica corregida') <> 200 then
        raise exception 'No se actualizó la cuenta existente';
    end if;
    datos := public.gineco_datos_cuenta(correo);
    if public.gineco_alias_cuenta('med-001', false) is not null
        or public.gineco_alias_cuenta('med-001', true) is not null
        or public.gineco_alias_cuenta('med-003', false) is distinct from correo
        or public.gineco_usuario_de_alias(correo) is distinct from uid
        or datos is distinct from '{"exequatur":"MED-003","nombre":"Médica corregida","administrador":false,"exequaturesAnteriores":["med-001"]}'::jsonb
        or public.gineco_editar_datos_cuenta('med-002','med-001','MED-001','Intento') <> 409 then
        raise exception 'Se perdió la vinculación a Auth o se pudo tomar el exequátur anterior';
    end if;
    if public.gineco_editar_datos_cuenta('med-003','med-003','med-003','Nombre cambiado') <> 200 then
        raise exception 'No se pudo actualizar el nombre y la capitalización';
    end if;
    if public.gineco_datos_cuenta(correo)->>'exequatur' is distinct from 'med-003' then
        raise exception 'No se guardó la capitalización';
    end if;
    if public.gineco_editar_datos_cuenta('med-003','med-001','MED-001','Nombre cambiado') <> 200 then
        raise exception 'No se pudo volver al exequátur anterior';
    end if;
    if public.gineco_datos_cuenta(correo)->'exequaturesAnteriores' is distinct from '["med-003"]'::jsonb then
        raise exception 'El nuevo histórico no identifica al mismo titular';
    end if;
end $$;

do $$
declare usuario text;
begin
    foreach usuario in array array['med-001','med-002'] loop
        if public.gineco_editar_profesional(usuario,usuario,usuario,'Médica','055','Obstetricia') <> 200 then
            raise exception 'No se pudo actualizar el perfil %', usuario;
        end if;
        if public.gineco_datos_cuenta(public.gineco_alias_cuenta(usuario,false))->>'matricula' is distinct from '055'
            or public.gineco_datos_cuenta(public.gineco_alias_cuenta(usuario,false))->>'especialidad' is distinct from 'Obstetricia' then
            raise exception 'Las cuentas individuales deben aceptar una matrícula compartida';
        end if;
    end loop;
    if public.gineco_editar_profesional('med-001','med-001','med-001','Nombre','','Otra') <> 400
        or has_function_privilege('authenticated','public.gineco_editar_profesional(text,text,text,text,text,text)','EXECUTE') then
        raise exception 'Validación o permisos del perfil profesional incorrectos';
    end if;
end $$;

rollback;
