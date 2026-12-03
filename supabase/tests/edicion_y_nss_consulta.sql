begin;
insert into gineco_privado.estacion values
    (sha256(convert_to('edicion-admision-qa', 'UTF8')), 'admision'),
    (sha256(convert_to('edicion-consulta-qa', 'UTF8')), 'consulta');
insert into gineco_privado.derivacion(id,visita,llegada,prioridad,campos)
values ('e6000000-0000-0000-0000-000000000001',600,'2026-12-03 08:00:00','',
        '{"nombre":"Paciente ficticia","nss":"007"}');

set local role anon;
select set_config('request.headers','{}',true);
do $$
begin
    begin
        perform public.reservar_edicion_consulta('e6000000-0000-0000-0000-000000000001',
            'e6000000-0000-0000-0000-000000000002','Turno A');
        raise exception 'Debe requerir credencial de consulta';
    exception when insufficient_privilege then null;
    end;
end $$;

select set_config('request.headers','{"x-gineco-estacion":"edicion-admision-qa"}',true);
do $$
begin
    begin
        perform public.leer_cambios_consulta_con_nss(0);
        raise exception 'Admisión no puede leer el listado de consulta';
    exception when insufficient_privilege then null;
    end;
end $$;

select set_config('request.headers','{"x-gineco-estacion":"edicion-consulta-qa"}',true);
do $$
declare
    derivacion_qa uuid := 'e6000000-0000-0000-0000-000000000001';
    primera uuid := 'e6000000-0000-0000-0000-000000000002';
    segunda uuid := 'e6000000-0000-0000-0000-000000000003';
    resultado jsonb;
    desde_inicial text;
begin
    resultado := public.reservar_edicion_consulta(derivacion_qa,primera,'Turno A');
    if resultado->>'propia' is distinct from 'true' then raise exception 'No obtuvo la reserva'; end if;
    desde_inicial := resultado->>'desde';
    perform public.liberar_edicion_consulta(derivacion_qa,segunda);
    resultado := public.reservar_edicion_consulta(derivacion_qa,segunda,'Turno B');
    if resultado->>'propia' is distinct from 'false' or resultado->>'medico' is distinct from 'Turno A'
        or resultado->>'desde' is distinct from desde_inicial then
        raise exception 'El segundo puesto debe ver quién tiene abierta la atención';
    end if;
    perform public.liberar_edicion_consulta(derivacion_qa,primera);
    if public.reservar_edicion_consulta(derivacion_qa,segunda,'Turno B')->>'propia' is distinct from 'true' then
        raise exception 'La reserva liberada no se reasignó';
    end if;
    perform public.registrar_cambios_consulta(jsonb_build_array(
        jsonb_build_object('evento',gen_random_uuid(),'id',derivacion_qa,'nombre','Paciente ficticia','cedula','','estado',1),
        jsonb_build_object('evento',gen_random_uuid(),'id',derivacion_qa,'nombre','Paciente ficticia','cedula','','estado',1,'nss','007-AB'),
        jsonb_build_object('evento',gen_random_uuid(),'id',derivacion_qa,'nombre','Paciente ficticia','cedula','','estado',2)));
    if (select array_agg(c.nss order by c.orden) from public.leer_cambios_consulta_con_nss(0) c where c.id=derivacion_qa)
        is distinct from array['007','007-AB','007-AB'] then
        raise exception 'Debe conservar la versión más reciente de NSS al leer eventos antiguos y modernos';
    end if;
end $$;

rollback;
